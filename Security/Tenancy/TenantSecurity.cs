using System.Security.Claims;
using Junina.SecurityAudit;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;

namespace curitibano.microservico.junina.Security.Tenancy;

public static class TenantPolicies
{
    public const string Context = "junina.tenant.experimental";
}
public sealed record TenantRequirement : IAuthorizationRequirement;

internal sealed class TenantHandler(ITenantContextResolver resolver, TenantContextState state,
    IHttpContextAccessor http, SecurityAuditRecorder audit) : AuthorizationHandler<TenantRequirement>
{
    protected override async Task HandleRequirementAsync(AuthorizationHandlerContext context, TenantRequirement requirement)
    {
        var request = http.HttpContext;
        if (request is null || AuthenticatedIdentity.From(context.User) is null) return;
        var selection = TenantSelection.Parse(request.Request);
        var result = selection.Status == TenantResolutionStatus.Resolved
            ? await resolver.ResolveAsync(context.User, selection.Id, AuditRegistration.Correlation(request), request.RequestAborted)
            : new TenantResolution(selection.Status, Reason: AuditReason.InvalidRequest);
        state.Set(result);
        var type = result.Status switch
        {
            TenantResolutionStatus.Resolved => SecurityAuditEventType.TenantResolved,
            TenantResolutionStatus.MissingSelection or TenantResolutionStatus.InvalidSelection => SecurityAuditEventType.TenantSelectionInvalid,
            TenantResolutionStatus.Unavailable => SecurityAuditEventType.TenantResolutionFailed,
            _ => SecurityAuditEventType.TenantResolutionDenied
        };
        var record = RequestAudit.Context(request, RequestAudit.Actor(request)) with
        { ResourceId = result.Context?.TenantId.ToString() };
        audit.TryWrite(type, record, result.Reason);
        if (result.Status == TenantResolutionStatus.Resolved) context.Succeed(requirement);
    }
}

public static class TenantSelection
{
    public static (TenantResolutionStatus Status, TenantId Id) Parse(HttpRequest request)
    {
        // There is no route selector. Reject alternate selectors to avoid ambiguous requests.
        if (request.Query.Keys.Any(k => k.Equals("tenantId", StringComparison.OrdinalIgnoreCase) ||
                k.Equals("tenant", StringComparison.OrdinalIgnoreCase) || k.Equals("X-Tenant-Id", StringComparison.OrdinalIgnoreCase))
            || request.RouteValues.Keys.Any(k => k.Equals("tenantId", StringComparison.OrdinalIgnoreCase) ||
                k.Equals("tenant", StringComparison.OrdinalIgnoreCase)))
            return (TenantResolutionStatus.InvalidSelection, default);
        if (!request.Headers.TryGetValue("X-Tenant-Id", out var values))
            return (TenantResolutionStatus.MissingSelection, default);
        if (values.Count != 1 || !TenantId.TryParse(values[0], out var id))
            return (TenantResolutionStatus.InvalidSelection, default);
        return (TenantResolutionStatus.Resolved, id);
    }
}

public static class TenantRegistration
{
    public static bool Enabled(IConfiguration config, IHostEnvironment env) =>
        env.IsEnvironment("Homologation") && config.GetValue<bool>("TenantLab:Enabled");

    public static IServiceCollection AddTenantLab(this IServiceCollection services, IConfiguration config, IHostEnvironment env)
    {
        if (config.GetValue<bool>("TenantLab:Enabled") && !env.IsEnvironment("Homologation"))
            throw new InvalidOperationException("Tenant lab requires Homologation.");
        if (Enabled(config, env))
        {
            var path = config["TenantLab:Path"];
            if (string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path))
                throw new InvalidOperationException("Tenant lab requires an absolute fixture path.");
            services.AddSingleton<ITenantMembershipStore>(new HomologationTenantStore(path));
        }
        else services.AddSingleton<ITenantMembershipStore, UnavailableTenantStore>();
        services.AddScoped<ITenantContextResolver, TenantContextResolver>();
        services.AddScoped<TenantContextState>();
        services.AddScoped<ITenantContextAccessor>(s => s.GetRequiredService<TenantContextState>());
        services.AddScoped<IAuthorizationHandler, TenantHandler>();
        services.AddAuthorization(options => options.AddPolicy(TenantPolicies.Context, p => p
            .AddAuthenticationSchemes(JwtBearerDefaults.AuthenticationScheme).RequireAuthenticatedUser()
            .AddRequirements(new TenantRequirement())));
        return services;
    }

    public static void MapTenantLab(this WebApplication app)
    {
        if (!Enabled(app.Configuration, app.Environment)) return;
        app.MapGet("/api/tenants/me", async (HttpContext http, ITenantContextResolver resolver) =>
        {
            try
            {
                var links = await resolver.ListAsync(http.User, http.RequestAborted);
                return Results.Ok(links.Select(x => new TenantChoice(x.Tenant.Id.Value, x.Tenant.Name)).ToArray());
            }
            catch (Exception) when (!http.RequestAborted.IsCancellationRequested)
            { return Results.StatusCode(StatusCodes.Status503ServiceUnavailable); }
        }).RequireAuthorization(PermissionCatalog.IdentityPolicy);
        app.MapGet("/api/tenants/context", (ITenantContextAccessor accessor) =>
        {
            var c = accessor.Current;
            return c is null ? Results.StatusCode(503) : Results.Ok(new TenantContextResponse(
                c.TenantId.Value, c.MembershipId, c.AuthorizationVersion, c.CorrelationId));
        }).RequireAuthorization(TenantPolicies.Context);
    }
}
public sealed record TenantChoice(Guid TenantId, string Name);
public sealed record TenantContextResponse(Guid TenantId, Guid MembershipId, int AuthorizationVersion, Guid CorrelationId);

