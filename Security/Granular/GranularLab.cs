using System.Security.Claims;
using System.Text.Json.Serialization;
using Junina.TenantPersistence;
using Junina.SecurityAudit;
using curitibano.microservico.junina.Security.Tenancy;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace curitibano.microservico.junina.Security.Granular;

public interface IGranularResources
{
    Task<IReadOnlyList<ResourceDescriptor>> ScopesAsync(CancellationToken ct);
    Task<ResourceDescriptor?> DescribeAsync(LabResourceKind kind, Guid id, CancellationToken ct);
    Task<IReadOnlyList<Product>> ProductsAsync(CancellationToken ct);
    Task<Guid?> CreateProductAsync(Guid company, string sku, Func<CancellationToken, Task<bool>> revalidate, CancellationToken ct);
}

internal sealed record LabScope(Guid TenantId) : ITenantOperationScope;
internal sealed class SqliteGranularResources : IGranularResources, IDisposable
{
    private readonly TenantLabDbContext db;
    public SqliteGranularResources(IConfiguration config, ITenantContextAccessor accessor)
    {
        var tenant = accessor.Current?.TenantId.Value ?? throw new InvalidOperationException("Missing validated tenant.");
        db = new(LabDatabaseOptions.Open(config), new LabScope(tenant));
    }
    public async Task<ResourceDescriptor?> DescribeAsync(LabResourceKind kind, Guid id, CancellationToken ct) =>
        await db.DescribeAsync(kind, id, ct) is { } row ? ResourceDescriptor.From(row) : null;
    public async Task<IReadOnlyList<ResourceDescriptor>> ScopesAsync(CancellationToken ct) =>
        (await db.ListScopesAsync(ct)).Select(ResourceDescriptor.From).ToArray();
    public Task<IReadOnlyList<Product>> ProductsAsync(CancellationToken ct) => ProductsCore(ct);
    private async Task<IReadOnlyList<Product>> ProductsCore(CancellationToken ct) => await db.ListProductsAsync(ct);
    public Task<Guid?> CreateProductAsync(Guid company, string sku, Func<CancellationToken, Task<bool>> revalidate, CancellationToken ct) =>
        db.CreateProductAsync(company, sku, revalidate, ct);
    public void Dispose() => db.Dispose();
}

internal static class LabDatabaseOptions
{
    internal static string PathFor(IConfiguration config)
    {
        var path = config["AuthorizationLab:DatabasePath"];
        if (path is null || !Path.IsPathFullyQualified(path) ||
            !string.Equals(Path.GetDirectoryName(Path.GetFullPath(path)), Path.GetFullPath(Path.GetTempPath()).TrimEnd(Path.DirectorySeparatorChar), StringComparison.OrdinalIgnoreCase) ||
            !System.Text.RegularExpressions.Regex.IsMatch(Path.GetFileName(path), @"^junina-auth-lab-[0-9a-f]{32}\.sqlite$"))
            throw new InvalidOperationException("A unique temporary lab database path is required.");
        return path;
    }
    internal static DbContextOptions<TenantLabDbContext> Open(IConfiguration config)
    {
        var cs = new SqliteConnectionStringBuilder { DataSource = PathFor(config), Mode = SqliteOpenMode.ReadWrite,
            ForeignKeys = true, Pooling = false }.ToString();
        return new DbContextOptionsBuilder<TenantLabDbContext>().UseSqlite(cs).Options;
    }
}

public static class AuthorizationLabIds
{
    public static readonly Guid TenantA = Guid.Parse("01900000-0000-7000-8000-000000000001");
    public static readonly Guid TenantB = Guid.Parse("01900000-0000-7000-8000-000000000002");
    public static Guid Id(int tenant, int number) => Guid.Parse($"01910000-0000-7000-{tenant:0000}-{number:000000000000}");
}

// This service creates only a new, uniquely named SQLite laboratory file. No migrations are run.
internal sealed class AuthorizationLabSeeder(IConfiguration config) : IHostedService
{
    private string? ownedPath;
    public async Task StartAsync(CancellationToken ct)
    {
        var path = LabDatabaseOptions.PathFor(config);
        using (new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None)) { }
        ownedPath = path;
        try { await SeedAsync(path, ct); }
        catch { RemoveOwnedDatabase(); throw; }
    }
    private async Task SeedAsync(string path, CancellationToken ct)
    {
        var options = LabDatabaseOptions.Open(config);
        using (var schema = new TenantLabDbContext(options, new LabScope(AuthorizationLabIds.TenantA)))
        {
            await using var connection = new SqliteConnection(new SqliteConnectionStringBuilder {
                DataSource = path, Mode = SqliteOpenMode.ReadWrite, ForeignKeys = true, Pooling = false }.ToString());
            await connection.OpenAsync(ct);
            await using var command = connection.CreateCommand();
            command.CommandText = schema.Database.GenerateCreateScript();
            await command.ExecuteNonQueryAsync(ct);
        }
        foreach (var (tenant, number) in new[] { (AuthorizationLabIds.TenantA, 1), (AuthorizationLabIds.TenantB, 2) })
        {
            using var db = new TenantLabDbContext(options, new LabScope(tenant));
            db.Tenants.Add(new LabTenant { TenantId = tenant, Name = "Synthetic" });
            for (var i = 1; i <= 2; i++)
            {
                var company = AuthorizationLabIds.Id(number, i * 10);
                var establishment = AuthorizationLabIds.Id(number, i * 10 + 1);
                db.Companies.Add(new Company { TenantId = tenant, Id = company, Name = "Synthetic company" });
                db.Establishments.Add(new Establishment { TenantId = tenant, Id = establishment, CompanyId = company, Name = "Synthetic site" });
                db.Events.Add(new LabEvent { TenantId = tenant, Id = AuthorizationLabIds.Id(number, i * 10 + 2),
                    CompanyId = company, EstablishmentId = establishment, Name = "Synthetic event" });
                db.Products.Add(new Product { TenantId = tenant, Id = AuthorizationLabIds.Id(number, i * 10 + 3),
                    CompanyId = company, Sku = "synthetic-" + i });
                db.Stocks.Add(new Stock { TenantId = tenant, Id = AuthorizationLabIds.Id(number, i * 10 + 4),
                    CompanyId = company, EstablishmentId = establishment, ProductId = AuthorizationLabIds.Id(number, i * 10 + 3), Quantity = 10 });
            }
            await db.SaveChangesAsync(ct);
        }
    }
    private void RemoveOwnedDatabase()
    {
        if (ownedPath is not { } path) return;
        File.Delete(path);
        ownedPath = null;
    }
    public Task StopAsync(CancellationToken ct)
    {
        RemoveOwnedDatabase();
        return Task.CompletedTask;
    }
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CreateLabProduct(string Sku);

public static class GranularLab
{
    public const string Policy = "junina.granular.resource";
    public static IServiceCollection AddGranularLab(this IServiceCollection services, IConfiguration config, IHostEnvironment env)
    {
        if (!config.GetValue<bool>("AuthorizationLab:Enabled")) return services;
        if (!env.IsEnvironment("Homologation") || !TenantRegistration.Enabled(config, env))
            throw new InvalidOperationException("Granular authorization requires the enabled homologation tenant lab.");
        var path = config["AuthorizationLab:SourcePath"];
        if (string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path))
            throw new InvalidOperationException("An absolute authorization fixture path is required.");
        LabDatabaseOptions.PathFor(config);
        services.AddSingleton<IAuthorizationSource>(new HomologationAuthorizationSource(path));
        services.AddSingleton(TimeProvider.System);
        services.AddScoped<GranularEvaluator>();
        services.AddScoped<IAuthorizationHandler, GranularAuthorizationHandler>();
        services.AddScoped<IGranularResources, SqliteGranularResources>();
        services.AddAuthorization(o => o.AddPolicy(Policy, p => p.RequireAuthenticatedUser().AddRequirements(new GranularRequirement())));
        if (config.GetValue<bool>("AuthorizationLab:SeedDatabase")) services.AddHostedService<AuthorizationLabSeeder>();
        return services;
    }

    private static async Task<AuthorizationDecision> Decide(ClaimsPrincipal user, IAuthorizationService auth, string permission, ResourceDescriptor resource)
    {
        var request = new ResourceAuthorization(permission, resource);
        await auth.AuthorizeAsync(user, request, Policy);
        return request.Decision ?? new(false, DecisionReason.Denied, default);
    }
    private static IResult Failure(DecisionReason reason) =>
        Results.StatusCode(reason == DecisionReason.Source ? 503 : 404);

    public static void MapGranularLab(this WebApplication app)
    {
        if (!app.Environment.IsEnvironment("Homologation") || !app.Configuration.GetValue<bool>("AuthorizationLab:Enabled")) return;
        var group = app.MapGroup("/api/lab/authorization").RequireAuthorization(TenantPolicies.Context);
        group.MapGet("/scopes", async (HttpContext http, ITenantContextAccessor context, IAuthorizationSource source,
            IGranularResources resources, IAuthorizationService auth, RequestAudit audit, CancellationToken ct) =>
        {
            var tenant = context.Current!;
            AuthorizationSnapshot? snapshot;
            try { snapshot = await source.ReadAsync(tenant.Identity, tenant, ct); }
            catch (Exception) when (!ct.IsCancellationRequested) {
                audit.Write(SecurityAuditEventType.GranularSourceFailed, reason: AuditReason.StorageFailure);
                return Results.StatusCode(503);
            }
            if (snapshot is null || snapshot.Version.Value != tenant.AuthorizationVersion) {
                audit.Write(SecurityAuditEventType.GranularVersionChanged, reason: AuditReason.PermissionDenied);
                return Results.StatusCode(403);
            }
            var result = new List<object>();
            foreach (var descriptor in await resources.ScopesAsync(ct))
            {
                var permissions = new List<string>();
                foreach (var permission in GranularCatalog.Permissions.Values.Where(p => p.Implemented && p.Target == descriptor.Kind))
                {
                    var decision = await Decide(http.User, auth, permission.Name, descriptor);
                    if (decision.Reason == DecisionReason.Source) return Results.StatusCode(503);
                    if (decision.Allowed) permissions.Add(permission.Name);
                }
                if (permissions.Count > 0) result.Add(new { kind = descriptor.Kind.ToString(), descriptor.Id, permissions });
            }
            return Results.Ok(result);
        });
        group.MapGet("/resources/{kind}/{id}", async (string kind, string id, HttpContext http, IGranularResources resources,
            IAuthorizationService auth, CancellationToken ct) =>
        {
            if (!Enum.GetNames<LabResourceKind>().Contains(kind, StringComparer.OrdinalIgnoreCase) ||
                !Enum.TryParse<LabResourceKind>(kind, true, out var parsed) || !Guid.TryParseExact(id, "D", out var key) || key == Guid.Empty)
                return Results.BadRequest();
            var permission = parsed switch {
                LabResourceKind.Tenant => "tenant.read", LabResourceKind.Company => "company.read",
                LabResourceKind.Establishment => "establishment.read", LabResourceKind.Event => "event.read",
                LabResourceKind.Product => "product.read", LabResourceKind.Inventory => "inventory.read", _ => null };
            if (permission is null) return Results.NotFound();
            var resource = await resources.DescribeAsync(parsed, key, ct);
            if (resource is null) return Results.NotFound();
            var decision = await Decide(http.User, auth, permission, resource);
            return decision.Allowed ? Results.Ok(resource) : Failure(decision.Reason);
        });
        group.MapGet("/permissions/{kind}/{id}", async (string kind, string id, HttpContext http,
            IGranularResources resources, IAuthorizationService auth, CancellationToken ct) =>
        {
            if (!Enum.GetNames<LabResourceKind>().Contains(kind, StringComparer.OrdinalIgnoreCase) ||
                !Enum.TryParse<LabResourceKind>(kind, true, out var parsed) || !Guid.TryParseExact(id, "D", out var key) || key == Guid.Empty)
                return Results.BadRequest();
            var resource = await resources.DescribeAsync(parsed, key, ct);
            if (resource is null) return Results.NotFound();
            var permissions = new List<string>();
            foreach (var permission in GranularCatalog.Permissions.Values.Where(p => p.Implemented && p.Target == parsed))
            {
                var decision = await Decide(http.User, auth, permission.Name, resource);
                if (decision.Reason == DecisionReason.Source) return Results.StatusCode(503);
                if (decision.Allowed) permissions.Add(permission.Name);
            }
            return permissions.Count == 0 ? Results.NotFound() : Results.Ok(permissions);
        });
        group.MapGet("/products", async (HttpContext http, IGranularResources resources, IAuthorizationService auth, CancellationToken ct) =>
        {
            var result = new List<object>();
            foreach (var product in await resources.ProductsAsync(ct))
            {
                var resource = await resources.DescribeAsync(LabResourceKind.Product, product.Id, ct);
                if (resource is null) continue;
                var decision = await Decide(http.User, auth, "product.read", resource);
                if (decision.Reason == DecisionReason.Source) return Results.StatusCode(503);
                if (decision.Allowed) result.Add(new { product.Id, product.CompanyId, product.Sku });
            }
            return Results.Ok(result);
        });
        group.MapPost("/companies/{id}/products", async (string id, CreateLabProduct body, HttpContext http,
            IGranularResources resources, IAuthorizationService auth, CancellationToken ct) =>
        {
            if (!Guid.TryParseExact(id, "D", out var company) || company == Guid.Empty ||
                string.IsNullOrWhiteSpace(body.Sku) || body.Sku.Length > 64) return Results.BadRequest();
            var resource = await resources.DescribeAsync(LabResourceKind.Company, company, ct);
            if (resource is null) return Results.NotFound();
            var initial = await Decide(http.User, auth, "product.create", resource);
            if (!initial.Allowed) return Failure(initial.Reason);
            DecisionReason finalReason = DecisionReason.Denied;
            Guid? created;
            try { created = await resources.CreateProductAsync(company, body.Sku, async token => {
                var fresh = await resources.DescribeAsync(LabResourceKind.Company, company, token);
                if (fresh is null || fresh != resource) return false;
                var decision = await Decide(http.User, auth, "product.create", fresh);
                finalReason = decision.Reason;
                return decision.Allowed && decision.Version == initial.Version;
            }, ct); }
            catch (DbUpdateException) { return Results.StatusCode(409); }
            return created is { } key ? Results.Created($"/api/lab/authorization/resources/Product/{key:D}", new { id = key })
                : Failure(finalReason);
        });
    }
}
