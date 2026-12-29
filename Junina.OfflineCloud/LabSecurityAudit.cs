using Junina.SecurityAudit;

namespace Junina.OfflineCloud;

internal static class LabSecurityAudit
{
    private static readonly object Key = new();
    private static readonly object HandledKey = new();
    public static void Handled(HttpContext context) => context.Items[HandledKey] = true;
    public static bool WasHandled(HttpContext context) => context.Items.ContainsKey(HandledKey);
    public static void Add(IServiceCollection services, IConfiguration config, IHostEnvironment env)
    {
        bool export = config.GetValue<bool>("SecurityAudit:LabExport");
        if (export && !env.IsEnvironment("Homologation")) throw new InvalidOperationException("Lab export requires Homologation.");
        var limits = config.GetSection("SecurityAudit:Limits").Get<AuditLimits>() ?? new AuditLimits();
        limits.Validate();
        services.AddHttpContextAccessor();
        services.AddSingleton<ISecurityAuditStore>(_ => SecurityAuditStores.Create(limits, export));
        services.AddSingleton<ISecurityAuditWriter, SecurityAuditWriter>();
        services.AddSingleton<ISecurityAuditVerifier, SecurityAuditVerifier>();
        services.AddSingleton(s => new SecurityAuditRecorder(s.GetRequiredService<ISecurityAuditWriter>(),
            reason => s.GetRequiredService<ILoggerFactory>().CreateLogger("SecurityAudit")
                .LogWarning("Security audit unavailable {Reason}", reason)));
    }
    public static Guid Correlation(HttpContext context)
    {
        if (context.Items.TryGetValue(Key, out var value) && value is Guid id) return id;
        var created = Guid.NewGuid();
        context.Items[Key] = created;
        return created;
    }
    public static void Use(WebApplication app) => app.Use(async (http, next) =>
    {
        var id = Correlation(http);
        http.Response.OnStarting(() => { http.Response.Headers["X-Correlation-Id"] = id.ToString("D"); return Task.CompletedTask; });
        await next();
    });
    public static void Write(SecurityAuditRecorder? recorder, HttpContext? http, SecurityAuditEventType type,
        AuditActor actor, AuditReason reason = AuditReason.None, string? resource = null)
    {
        if (recorder is null) return;
        var context = SecurityAuditContext.Create(AuditSource.Cloud, actor);
        if (http is not null) context = context with { CorrelationId = Correlation(http) };
        recorder.TryWrite(type, context with { ResourceId = resource }, reason);
    }
}
