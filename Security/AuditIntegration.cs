using System.Diagnostics;
using curitibano.microservico.junina.Security.Tenancy;
using Junina.SecurityAudit;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Policy;

namespace curitibano.microservico.junina.Security;

public static class AuditRegistration
{
    public static IServiceCollection AddSecurityAudit(this IServiceCollection services, IConfiguration config, IHostEnvironment env)
    {
        bool export = config.GetValue<bool>("SecurityAudit:LabExport");
        if (export && !env.IsEnvironment("Homologation")) throw new InvalidOperationException("Lab audit export requires Homologation.");
        var limits = config.GetSection("SecurityAudit:Limits").Get<AuditLimits>() ?? new AuditLimits();
        limits.Validate();
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<ISecurityAuditStore>(_ => SecurityAuditStores.Create(limits, export));
        services.AddSingleton<ISecurityAuditWriter, SecurityAuditWriter>();
        services.AddSingleton<ISecurityAuditVerifier, SecurityAuditVerifier>();
        services.AddSingleton(s => new SecurityAuditRecorder(s.GetRequiredService<ISecurityAuditWriter>(),
            reason => s.GetRequiredService<ILoggerFactory>().CreateLogger("SecurityAudit")
                .LogWarning("Security audit unavailable {Reason}", reason)));
        services.AddScoped<RequestAudit>();
        services.AddSingleton<IAuthorizationMiddlewareResultHandler, AuditAuthorizationResultHandler>();
        return services;
    }
    private static readonly object CorrelationKey = new();
    public static Guid Correlation(HttpContext http)
    {
        if (http.Items.TryGetValue(CorrelationKey, out var value) && value is Guid id) return id;
        var created = Guid.NewGuid();
        http.Items[CorrelationKey] = created;
        return created;
    }
    public static IApplicationBuilder UseSecurityAuditCorrelation(this IApplicationBuilder app) =>
        app.Use(async (http, next) =>
        {
            var id = Correlation(http);
            http.Response.OnStarting(() => { http.Response.Headers["X-Correlation-Id"] = id.ToString("D"); return Task.CompletedTask; });
            await next();
        });
}

public sealed class RequestAudit(SecurityAuditRecorder recorder, IHttpContextAccessor accessor, ILogger<RequestAudit> logger)
{
    public static SecurityAuditContext Context(HttpContext http, AuditActor actor) =>
        SecurityAuditContext.Create(AuditSource.CommercialApi, actor) with { CorrelationId = AuditRegistration.Correlation(http) };
    public static AuditActor Actor(HttpContext http, bool edge = false)
    {
        var id = AuthenticatedIdentity.From(http.User);
        if (id is null) return AuditActor.Anonymous();
        return edge ? AuditActor.Edge(id.Issuer, id.Subject, http.RequestServices.GetService<EdgeAccess>()?.Device?.EdgeId)
            : AuditActor.Human(id.Issuer, id.Subject);
    }
    public void Write(SecurityAuditEventType type, int? resourceId = null, AuditReason reason = AuditReason.None)
    {
        try
        {
            var http = accessor.HttpContext;
            if (http is null) return;
            var context = Context(http, Actor(http)) with { ResourceId = resourceId?.ToString(System.Globalization.CultureInfo.InvariantCulture) };
            recorder.TryWrite(type, context, reason);
        }
        catch (Exception) { try { logger.LogWarning("Security audit context unavailable."); } catch (Exception) { } }
    }
    public static void RejectedToken(HttpContext http, bool edge)
    {
        var recorder = http.RequestServices.GetRequiredService<SecurityAuditRecorder>();
        var context = Context(http, AuditActor.Anonymous());
        recorder.TryWrite(SecurityAuditEventType.TokenRejected, context, AuditReason.InvalidToken);
        if (edge) recorder.TryWrite(SecurityAuditEventType.EdgeAuthenticationFailed, context, AuditReason.InvalidToken);
    }
}

public sealed class AuditAuthorizationResultHandler(SecurityAuditRecorder recorder) : IAuthorizationMiddlewareResultHandler
{
    private readonly AuthorizationMiddlewareResultHandler fallback = new();
    public async Task HandleAsync(RequestDelegate next, HttpContext context, AuthorizationPolicy policy, PolicyAuthorizationResult result)
    {
        bool edge = policy.Requirements.OfType<EdgeRequirement>().Any();
        var audit = RequestAudit.Context(context, RequestAudit.Actor(context, edge));
        if (result.Succeeded)
        {
            if (edge) recorder.TryWrite(SecurityAuditEventType.EdgeAuthenticationSucceeded, audit);
            recorder.TryWrite(SecurityAuditEventType.AuthorizationGranted, audit);
        }
        else
        {
            recorder.TryWrite(SecurityAuditEventType.AuthorizationDenied, audit,
                result.Challenged ? AuditReason.MissingIdentity : AuditReason.PermissionDenied);
            if (edge && !result.Challenged)
            {
                var device = context.RequestServices.GetService<EdgeAccess>()?.Device;
                if (device is null)
                    recorder.TryWrite(SecurityAuditEventType.EdgeIdentityRejected, audit, AuditReason.UnknownDevice);
                else if (device.State != EdgeDeviceState.Active)
                    recorder.TryWrite(SecurityAuditEventType.EdgeAuthenticationFailed, audit,
                        device.State == EdgeDeviceState.Revoked ? AuditReason.DeviceRevoked : AuditReason.DeviceSuspended);
            }
        }
        if (result.Forbidden && policy.Requirements.OfType<TenantRequirement>().Any())
        {
            var resolution = context.RequestServices.GetRequiredService<TenantContextState>().Resolution;
            var status = resolution?.Status switch
            {
                TenantResolutionStatus.MissingSelection or TenantResolutionStatus.InvalidSelection => 400,
                TenantResolutionStatus.Unavailable => 503,
                _ => 403
            };
            context.Response.StatusCode = status;
            return;
        }
        await fallback.HandleAsync(next, context, policy, result);
    }
}

