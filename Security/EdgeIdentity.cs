using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Options;

namespace curitibano.microservico.junina.Security;

public sealed class HumanClientOptions
{
    public string[] ClientIds { get; set; } = [];
}

public static class TokenClient
{
    public static string? From(ClaimsPrincipal principal)
    {
        if (principal.Identity?.IsAuthenticated != true) return null;
        var azp = principal.FindAll("azp").Select(c => c.Value).Distinct(StringComparer.Ordinal).ToArray();
        var client = principal.FindAll("client_id").Select(c => c.Value).Distinct(StringComparer.Ordinal).ToArray();
        if (azp.Length > 1 || client.Length > 1 || (azp.Length == 1 && client.Length == 1 && azp[0] != client[0]))
            return null;
        var value = azp.SingleOrDefault() ?? client.SingleOrDefault();
        return string.IsNullOrWhiteSpace(value) ? null : value;
    }
}

public sealed class HumanClientPolicy(IOptions<HumanClientOptions> options)
{
    public bool Allows(string? client) => client is not null && options.Value.ClientIds.Contains(client, StringComparer.Ordinal);
}

public enum EdgeDeviceState { PendingActivation, Active, Suspended, Revoked }

public sealed record EdgeScopeReferences(string? Tenant, string? Company, string? Establishment,
    string? Event, string? Register);

public sealed record EdgeDevice(Guid EdgeId, string Issuer, string ExternalSubject, string OAuthClientId,
    EdgeDeviceState State, DateTimeOffset RegisteredAt, DateTimeOffset? ActivatedAt,
    DateTimeOffset? RevokedAt, int CredentialVersion, EdgeScopeReferences? Scope);

public sealed record EdgeIdentity(string Issuer, string Subject, string ClientId)
{
    public static EdgeIdentity? From(ClaimsPrincipal principal)
    {
        var identity = AuthenticatedIdentity.From(principal);
        var client = TokenClient.From(principal);
        return identity is null || client is null ? null : new(identity.Issuer, identity.Subject, client);
    }
}

// Future enrollment contracts. Implementations must authorize administrators, issue short-lived
// single-use challenges and atomically consume them after device proof. No public endpoint is exposed.
public sealed record EdgeActivationGrant(string Reference, DateTimeOffset ExpiresAt);
public sealed record EdgeActivationProof(string Reference, string Proof);
public interface IEdgeEnrollment
{
    ValueTask<EdgeActivationGrant> AuthorizeAsync(Guid edgeId, AuthenticatedIdentity administrator,
        CancellationToken cancellationToken = default);
    ValueTask<EdgeDevice> ActivateAsync(EdgeActivationProof proof, CancellationToken cancellationToken = default);
}

public static class EdgePermissions
{
    public const string IdentityRead = "edge.identity.read";
    public const string HeartbeatWrite = "edge.heartbeat.write";
    public const string Scheme = "EdgeBearer";
    public static bool Contains(string permission) => permission is IdentityRead or HeartbeatWrite;
}

public sealed record EdgeRegistration(EdgeDevice Device, IReadOnlySet<string> Permissions);

public interface IEdgeRegistry
{
    ValueTask<EdgeRegistration?> ResolveAsync(EdgeIdentity identity, CancellationToken cancellationToken = default);
}

public sealed class EdgeRegistrationOptions
{
    public Guid EdgeId { get; set; }
    public string Issuer { get; set; } = "";
    public string Subject { get; set; } = "";
    public string ClientId { get; set; } = "";
    public EdgeDeviceState State { get; set; }
    public DateTimeOffset RegisteredAt { get; set; }
    public DateTimeOffset? ActivatedAt { get; set; }
    public DateTimeOffset? RevokedAt { get; set; }
    public int CredentialVersion { get; set; }
    public EdgeScopeReferences? Scope { get; set; }
    public string[] Permissions { get; set; } = [];
}

// A server-controlled, immutable snapshot for disposable environments only.
public sealed class HomologationEdgeRegistry : IEdgeRegistry
{
    private readonly Dictionary<EdgeIdentity, EdgeRegistration> _devices = new();

    public HomologationEdgeRegistry(IConfiguration configuration, IHostEnvironment environment, HumanClientPolicy humans)
    {
        if (!configuration.GetValue<bool>("Edge:EnableHomologationRegistry")) return;
        if (!environment.IsDevelopment() && !environment.IsEnvironment("Homologation"))
            throw new InvalidOperationException("The temporary Edge registry is forbidden in this environment.");

        var ids = new HashSet<Guid>();
        var clients = new HashSet<(string, string)>();
        var subjects = new HashSet<(string, string)>();
        foreach (var section in configuration.GetSection("Edge:Devices").GetChildren())
        {
            var o = section.Get<EdgeRegistrationOptions>() ?? throw new InvalidOperationException("Invalid Edge registration.");
            if (o.EdgeId == Guid.Empty || !ids.Add(o.EdgeId) || string.IsNullOrWhiteSpace(o.Issuer)
                || string.IsNullOrWhiteSpace(o.Subject) || string.IsNullOrWhiteSpace(o.ClientId)
                || humans.Allows(o.ClientId) || !clients.Add((o.Issuer, o.ClientId))
                || !subjects.Add((o.Issuer, o.Subject)) || o.CredentialVersion < 1
                || o.RegisteredAt == default || !Enum.IsDefined(o.State)
                || o.Permissions.Any(p => !EdgePermissions.Contains(p))
                || (o.ActivatedAt is not null && o.ActivatedAt < o.RegisteredAt)
                || (o.RevokedAt is not null && o.RevokedAt < o.RegisteredAt)
                || (o.State == EdgeDeviceState.PendingActivation && (o.ActivatedAt is not null || o.RevokedAt is not null))
                || (o.State is EdgeDeviceState.Active or EdgeDeviceState.Suspended
                    && (o.ActivatedAt is null || o.RevokedAt is not null))
                || (o.State == EdgeDeviceState.Revoked && o.RevokedAt is null))
                throw new InvalidOperationException("Invalid or duplicate Edge registration.");

            var identity = new EdgeIdentity(o.Issuer, o.Subject, o.ClientId);
            _devices.Add(identity, new(new(o.EdgeId, o.Issuer, o.Subject, o.ClientId, o.State, o.RegisteredAt,
                o.ActivatedAt, o.RevokedAt, o.CredentialVersion, o.Scope), o.Permissions.ToHashSet(StringComparer.Ordinal)));
        }
    }

    public ValueTask<EdgeRegistration?> ResolveAsync(EdgeIdentity identity, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return ValueTask.FromResult(_devices.GetValueOrDefault(identity));
    }
}

public sealed record EdgeRequirement(string Permission) : IAuthorizationRequirement;

public sealed class EdgeAccess
{
    public EdgeDevice? Device { get; internal set; }
}

public sealed class EdgePermissionHandler(IEdgeRegistry registry, EdgeAccess access, ILogger<EdgePermissionHandler> logger)
    : AuthorizationHandler<EdgeRequirement>
{
    protected override async Task HandleRequirementAsync(AuthorizationHandlerContext context, EdgeRequirement requirement)
    {
        var identity = EdgeIdentity.From(context.User);
        if (identity is null || !EdgePermissions.Contains(requirement.Permission)) return;
        try
        {
            var registration = await registry.ResolveAsync(identity);
            var device = registration?.Device;
            if (registration?.Permissions.Contains(requirement.Permission) == true
                && device is { State: EdgeDeviceState.Active, ActivatedAt: not null, RevokedAt: null }
                && device.Issuer == identity.Issuer && device.ExternalSubject == identity.Subject
                && device.OAuthClientId == identity.ClientId)
            {
                access.Device = device;
                context.Succeed(requirement);
            }
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogWarning("Edge registry resolution failed. Access denied.");
            context.Fail();
        }
    }
}

public static class EdgeAuthorization
{
    public static IServiceCollection AddEdgeAuthorization(this IServiceCollection services)
    {
        services.AddSingleton<IEdgeRegistry, HomologationEdgeRegistry>();
        services.AddScoped<EdgeAccess>();
        services.AddScoped<IAuthorizationHandler, EdgePermissionHandler>();
        services.AddAuthorization(options =>
        {
            foreach (var permission in new[] { EdgePermissions.IdentityRead, EdgePermissions.HeartbeatWrite })
            {
                var name = permission;
                options.AddPolicy(name, p => p.AddAuthenticationSchemes(EdgePermissions.Scheme)
                    .RequireAuthenticatedUser().AddRequirements(new EdgeRequirement(name)));
            }
        });
        return services;
    }
}
