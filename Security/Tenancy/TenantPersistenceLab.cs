using Junina.TenantPersistence;
using Junina.SecurityAudit;
using Microsoft.Data.SqlClient;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace curitibano.microservico.junina.Security.Tenancy;

internal sealed class ValidatedTenantScope(ITenantContextAccessor accessor) : ITenantOperationScope
{
    public Guid TenantId => accessor.Current?.TenantId.Value
        ?? throw new InvalidOperationException("A validated tenant context is required.");
}

internal sealed class TenantPersistenceAudit(RequestAudit audit) : ITenantPersistenceAudit
{
    public void Record(TenantPersistenceSignal signal) => audit.Write(signal switch {
        TenantPersistenceSignal.OwnershipDenied => SecurityAuditEventType.TenantPersistenceDenied,
        TenantPersistenceSignal.IntegrityFailed => SecurityAuditEventType.TenantPersistenceIntegrityFailed,
        TenantPersistenceSignal.SessionFailed => SecurityAuditEventType.TenantPersistenceSessionFailed,
        _ => throw new ArgumentOutOfRangeException(nameof(signal))
    });
}

public static class TenantPersistenceLab
{
    public static IServiceCollection AddTenantPersistenceLab(this IServiceCollection services, IConfiguration config, IHostEnvironment env)
    {
        if (!config.GetValue<bool>("TenantPersistence:Enabled")) return services;
        if (!env.IsEnvironment("Homologation") || !TenantRegistration.Enabled(config, env))
            throw new InvalidOperationException("Tenant persistence requires the explicitly enabled homologation lab.");
        var cs = new SqlConnectionStringBuilder(config["TenantPersistence:ConnectionString"]
            ?? throw new InvalidOperationException("Missing lab connection configuration."));
        var host = cs.DataSource.Split(',')[0];
        if (!cs.InitialCatalog.StartsWith("JuninaTenantLab_", StringComparison.Ordinal) ||
            host is not ("localhost" or "127.0.0.1") || cs.Pooling || cs.MultipleActiveResultSets || cs.ConnectRetryCount != 0 ||
            string.IsNullOrWhiteSpace(cs.UserID) || cs.UserID.Equals("sa", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Only a dedicated loopback lab database and non-admin application login are permitted.");
        services.AddScoped<ITenantOperationScope, ValidatedTenantScope>();
        services.AddScoped<ITenantPersistenceAudit, TenantPersistenceAudit>();
        services.AddDbContext<TenantLabDbContext>(o => o.UseSqlServer(cs.ConnectionString));
        return services;
    }
    public static void MapTenantPersistenceLab(this WebApplication app)
    {
        if (!app.Environment.IsEnvironment("Homologation") || !app.Configuration.GetValue<bool>("TenantPersistence:Enabled")) return;
        app.MapGet("/api/lab/tenant-persistence/products", async ([FromServices] TenantLabDbContext db, [FromServices] RequestAudit audit, CancellationToken ct) =>
        {
            try
            {
                var products = await db.ListProductsAsync(ct);
                audit.Write(SecurityAuditEventType.TenantPersistenceRead);
                return Results.Ok(products.Select(x => new { x.Id, x.CompanyId, x.Sku }));
            }
            catch (Exception) when (!ct.IsCancellationRequested)
            {
                audit.Write(SecurityAuditEventType.TenantPersistenceFailed, reason: AuditReason.StorageFailure);
                return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);
            }
        }).RequireAuthorization(TenantPolicies.Context);
    }
}
