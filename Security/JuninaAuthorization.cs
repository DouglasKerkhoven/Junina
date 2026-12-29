using System.Security.Claims;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;

namespace curitibano.microservico.junina.Security;

public sealed record AuthenticatedIdentity(string Issuer, string Subject)
{
    public static AuthenticatedIdentity? From(ClaimsPrincipal principal)
    {
        if (principal.Identity?.IsAuthenticated != true) return null;
        var issuers = principal.FindAll("iss").Select(c => c.Value).Distinct(StringComparer.Ordinal).ToArray();
        var subjects = principal.FindAll("sub").Select(c => c.Value).Distinct(StringComparer.Ordinal).ToArray();
        return issuers.Length == 1 && subjects.Length == 1
            && !string.IsNullOrWhiteSpace(issuers[0]) && !string.IsNullOrWhiteSpace(subjects[0])
            ? new(issuers[0], subjects[0]) : null;
    }
}

public static class PermissionCatalog
{
    public const string ItemsRead = "items.read";
    public const string ItemsCreate = "items.create";
    public const string ItemsUpdate = "items.update";
    public const string ItemsDeactivate = "items.deactivate";
    public const string SalesCreate = "sales.create";
    public const string PaymentMethodsRead = "payment-methods.read";
    public const string ReportsRead = "reports.read";
    public const string UsersRead = "users.read";
    public const string UsersManage = "users.manage";
    public const string PermissionsManage = "permissions.manage";
    public const string IdentityPolicy = "junina.identity";

    public static IReadOnlyList<string> Commercial { get; } = Array.AsReadOnly(new[]
    {
        ItemsRead, ItemsCreate, ItemsUpdate, ItemsDeactivate, SalesCreate, PaymentMethodsRead, ReportsRead
    });

    public static bool IsCommercial(string permission) => Commercial.Contains(permission, StringComparer.Ordinal);

    // Explicit lists prevent future permissions from being granted implicitly.
    public static IReadOnlyList<string>? Profile(string name) => name switch
    {
        "Operador" => new[] { ItemsRead, SalesCreate, PaymentMethodsRead },
        "Supervisor" => new[] { ItemsRead, SalesCreate, PaymentMethodsRead, ItemsCreate, ItemsUpdate, ReportsRead },
        "Administrador" => new[] { ItemsRead, SalesCreate, PaymentMethodsRead, ItemsCreate, ItemsUpdate, ReportsRead, ItemsDeactivate },
        _ => null
    };
}

public interface IPermissionResolver
{
    ValueTask<IReadOnlySet<string>> ResolveAsync(AuthenticatedIdentity identity, CancellationToken cancellationToken = default);
}

// This source is deliberately unavailable outside explicitly enabled development/homologation.
public sealed class HomologationPermissionResolver : IPermissionResolver
{
    private readonly Dictionary<AuthenticatedIdentity, IReadOnlySet<string>> _grants = new();

    public HomologationPermissionResolver(IConfiguration configuration, IHostEnvironment environment)
    {
        if (!configuration.GetValue<bool>("Authorization:EnableHomologationGrants")) return;
        if (!environment.IsDevelopment() && !environment.IsEnvironment("Homologation"))
            throw new InvalidOperationException("Homologation grants are forbidden in this environment.");

        foreach (var entry in configuration.GetSection("Authorization:HomologationGrants").GetChildren())
        {
            var issuer = entry["Issuer"];
            var subject = entry["Subject"];
            var permissions = PermissionCatalog.Profile(entry["Profile"] ?? "");
            if (string.IsNullOrWhiteSpace(issuer) || string.IsNullOrWhiteSpace(subject) || permissions is null
                || !_grants.TryAdd(new(issuer, subject), permissions.ToHashSet(StringComparer.Ordinal)))
                throw new InvalidOperationException("Invalid or duplicate homologation grant.");
        }
    }

    public ValueTask<IReadOnlySet<string>> ResolveAsync(AuthenticatedIdentity identity, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return ValueTask.FromResult(_grants.TryGetValue(identity, out var permissions)
            ? permissions : (IReadOnlySet<string>)new HashSet<string>(StringComparer.Ordinal));
    }
}

public sealed record PermissionRequirement(string Permission) : IAuthorizationRequirement;

public sealed class PermissionHandler(IPermissionResolver resolver, ILogger<PermissionHandler> logger)
    : AuthorizationHandler<PermissionRequirement>
{
    protected override async Task HandleRequirementAsync(AuthorizationHandlerContext context, PermissionRequirement requirement)
    {
        var identity = AuthenticatedIdentity.From(context.User);
        if (identity is null || !PermissionCatalog.IsCommercial(requirement.Permission)) return;
        try
        {
            var permissions = await resolver.ResolveAsync(identity);
            if (permissions.Contains(requirement.Permission)) context.Succeed(requirement);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogWarning("Permission resolution failed. Access denied.");
            context.Fail();
        }
    }
}

public static class JuninaAuthorization
{
    public static IServiceCollection AddJuninaAuthorization(this IServiceCollection services)
    {
        services.AddHttpContextAccessor();
        services.AddSingleton<IPermissionResolver, HomologationPermissionResolver>();
        services.AddScoped<IAuthorizationHandler, PermissionHandler>();
        services.AddAuthorization(options =>
        {
            var deny = new AuthorizationPolicyBuilder(JwtBearerDefaults.AuthenticationScheme)
                .RequireAuthenticatedUser().RequireAssertion(_ => false).Build();
            options.DefaultPolicy = deny;
            options.FallbackPolicy = deny;
            options.AddPolicy(PermissionCatalog.IdentityPolicy, policy => policy
                .AddAuthenticationSchemes(JwtBearerDefaults.AuthenticationScheme).RequireAuthenticatedUser()
                .RequireAssertion(context => AuthenticatedIdentity.From(context.User) is not null));
            foreach (var permission in PermissionCatalog.Commercial)
            {
                var name = permission;
                options.AddPolicy(name, policy => policy.AddAuthenticationSchemes(JwtBearerDefaults.AuthenticationScheme)
                    .RequireAuthenticatedUser().AddRequirements(new PermissionRequirement(name)));
            }
        });
        return services;
    }
}
