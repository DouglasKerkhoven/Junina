using System.Data.Common;
using System.Text.Json;
using Junina.TenantPersistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Xunit;
using Xunit.Abstractions;

namespace Junina.TenantPersistence.Tests;

public sealed class SqlTheoryAttribute : TheoryAttribute
{
    public SqlTheoryAttribute() { if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("SQL_LAB_ADMIN"))) Skip = "Disposable SQL lab not configured."; }
}
public sealed class SqlFactAttribute : FactAttribute
{
    public SqlFactAttribute() { if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("SQL_LAB_ADMIN"))) Skip = "Disposable SQL lab not configured."; }
}

public sealed class PersistenceTests(ITestOutputHelper output)
{
    public static IEnumerable<object[]> Cases => new[] {
        "read", "cross-read", "insert-mismatch", "change-owner", "cross-update", "cross-delete",
        "cross-fk", "company-fk", "stock-fk", "sale-product-fk", "event-fk", "missing-context",
        "ignore-filters", "from-sql", "raw-sql", "bulk-update", "bulk-delete", "manual-attach",
        "concurrency", "model-cache", "rollback", "retry", "idempotency", "idempotency-race"
    }.Select(x => new object[] { x });

    [Theory, MemberData(nameof(Cases))]
    public Task Sqlite(string scenario) => Run(false, scenario);
    [SqlTheory, MemberData(nameof(Cases))]
    public Task SqlServer(string scenario) => Run(true, scenario);

    private static async Task Run(bool sql, string scenario)
    {
        await using var lab = await LabDatabase.Create(sql);
        var a = await Fixtures.SeedTenant(lab);
        var b = await Fixtures.SeedTenant(lab);
        using var db = lab.Context(a.Tenant);
        switch (scenario)
        {
            case "read":
                Assert.Equal(2, (await db.ListProductsAsync()).Count);
                Assert.NotNull(await db.FindProductAsync(a.Product));
                break;
            case "cross-read":
                Assert.Null(await db.FindProductAsync(b.Product));
                Assert.All(await db.ListProductsAsync(), x => Assert.Equal(a.Tenant, x.TenantId));
                break;
            case "insert-mismatch":
                db.Add(new Product { TenantId = b.Tenant, Id = LabIds.New(), CompanyId = b.Company, Sku = "bad" });
                await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
                break;
            case "change-owner":
                var p = (await db.FindProductAsync(a.Product))!;
                db.Attach(p);
                p.TenantId = b.Tenant;
                await Assert.ThrowsAnyAsync<InvalidOperationException>(() => db.SaveChangesAsync());
                break;
            case "cross-update":
                var foreign = new Product { TenantId = b.Tenant, Id = b.Product, CompanyId = b.Company, Sku = "bad" };
                db.Update(foreign);
                await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
                using (var check = lab.Context(b.Tenant)) Assert.Equal("P1", (await check.FindProductAsync(b.Product))!.Sku);
                break;
            case "cross-delete":
                db.Remove(new Product { TenantId = b.Tenant, Id = b.Product, CompanyId = b.Company, Sku = "P1" });
                await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
                using (var check = lab.Context(b.Tenant)) Assert.NotNull(await check.FindProductAsync(b.Product));
                break;
            case "cross-fk":
                db.Add(new Product { TenantId = a.Tenant, Id = LabIds.New(), CompanyId = b.Company, Sku = "bad" });
                await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
                break;
            case "company-fk":
            case "sale-product-fk":
                db.Add(new SaleItem { TenantId = a.Tenant, Id = LabIds.New(), CompanyId = a.Company,
                    SaleId = a.Sale, ProductId = scenario == "company-fk" ? a.OtherProduct : b.Product, Quantity = 1 });
                await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
                break;
            case "stock-fk":
                db.Add(new Stock { TenantId = a.Tenant, Id = LabIds.New(), CompanyId = a.Company,
                    EstablishmentId = a.OtherEstablishment, ProductId = a.Product, Quantity = 1 });
                await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
                break;
            case "event-fk":
                var ev = LabIds.New();
                db.Add(new LabEvent { TenantId = a.Tenant, Id = ev, CompanyId = a.OtherCompany, EstablishmentId = a.OtherEstablishment, Name = "E" });
                await db.SaveChangesAsync();
                db.Add(new Sale { TenantId = a.Tenant, Id = LabIds.New(), CompanyId = a.Company, EstablishmentId = a.Establishment, EventId = ev });
                await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
                break;
            case "missing-context":
                Assert.Throws<InvalidOperationException>(() => lab.Context(Guid.Empty));
                break;
            case "ignore-filters":
                await Assert.ThrowsAsync<InvalidOperationException>(() => db.ReadAsync(() => db.Products.IgnoreQueryFilters().ToListAsync()));
                break;
            case "from-sql":
                await Assert.ThrowsAsync<InvalidOperationException>(() => db.ReadAsync(() => db.Products.FromSqlRaw("SELECT * FROM Products").ToListAsync()));
                break;
            case "raw-sql":
                await Assert.ThrowsAsync<InvalidOperationException>(() => db.Database.ExecuteSqlRawAsync("DELETE FROM Products"));
                await Assert.ThrowsAsync<InvalidOperationException>(() => db.ReadAsync(() => db.Database.ExecuteSqlRawAsync("DELETE FROM Products")));
                await Assert.ThrowsAsync<InvalidOperationException>(() => db.ReadAsync(() => db.Database.SqlQueryRaw<Guid>("SELECT Id FROM Products").ToListAsync()));
                break;
            case "bulk-update":
                await Assert.ThrowsAsync<InvalidOperationException>(() => db.ReadAsync(() => db.Products.ExecuteUpdateAsync(u => u.SetProperty(x => x.Sku, "bad"))));
                break;
            case "bulk-delete":
                await Assert.ThrowsAsync<InvalidOperationException>(() => db.ReadAsync(() => db.Products.ExecuteDeleteAsync()));
                break;
            case "manual-attach":
                db.Attach(new Product { TenantId = b.Tenant, Id = b.Product, CompanyId = b.Company, Sku = "P1" });
                db.Entry(db.Products.Local.Single()).Property(x => x.Sku).IsModified = true;
                await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
                break;
            case "concurrency":
                await Task.WhenAll(Enumerable.Range(0, 16).Select(async i => {
                    using var other = lab.Context(i % 2 == 0 ? a.Tenant : b.Tenant);
                    var rows = await other.ListProductsAsync();
                    Assert.All(rows, x => Assert.Equal(i % 2 == 0 ? a.Tenant : b.Tenant, x.TenantId));
                }));
                break;
            case "model-cache":
                using (var other = lab.Context(b.Tenant)) {
                    Assert.Same(db.Model, other.Model);
                    Assert.NotNull(await other.FindProductAsync(b.Product));
                    Assert.Null(await other.FindProductAsync(a.Product));
                }
                break;
            case "rollback":
                // One valid row and one invalid FK in the same SaveChanges transaction.
                db.AddRange(new Product { TenantId = a.Tenant, Id = LabIds.New(), CompanyId = a.Company, Sku = "rollback" },
                    new Product { TenantId = a.Tenant, Id = LabIds.New(), CompanyId = b.Company, Sku = "invalid" });
                await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
                using (var check = lab.Context(a.Tenant)) Assert.DoesNotContain(await check.ListProductsAsync(), x => x.Sku == "rollback");
                break;
            case "retry":
                db.Add(new Product { TenantId = a.Tenant, Id = LabIds.New(), CompanyId = b.Company, Sku = "retry" });
                await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
                db.ChangeTracker.Clear();
                db.Add(new Product { Id = LabIds.New(), CompanyId = a.Company, Sku = "retry" });
                await db.SaveChangesAsync();
                Assert.Contains(await db.ListProductsAsync(), x => x.Sku == "retry" && x.TenantId == a.Tenant);
                break;
            case "idempotency-race":
                var raceOp = new LabOperation(a.Company, a.Establishment, LabIds.New(), Guid.Empty, "sale", LabIds.New());
                var results = await Task.WhenAll(Enumerable.Range(0, 6).Select(async _ => {
                    using var concurrent = lab.Context(a.Tenant);
                    return await new LabIdempotencyService(concurrent).ExecuteAsync(raceOp, "same", "result");
                }));
                Assert.Single(results, x => !x.Replayed);
                Assert.All(results, x => Assert.Equal("result", x.Result));
                break;
            case "idempotency":
                var op = new LabOperation(a.Company, a.Establishment, LabIds.New(), Guid.Empty, "sale", LabIds.New());
                var svc = new LabIdempotencyService(db);
                Assert.False((await svc.ExecuteAsync(op, "one", "A")).Replayed);
                Assert.True((await svc.ExecuteAsync(op, "one", "ignored")).Replayed);
                await Assert.ThrowsAsync<LabPayloadConflictException>(() => svc.ExecuteAsync(op, "two", "bad"));
                using (var other = lab.Context(b.Tenant)) {
                    var bOp = op with { CompanyId = b.Company, EstablishmentId = b.Establishment };
                    Assert.Equal("B", (await new LabIdempotencyService(other).ExecuteAsync(bOp, "one", "B")).Result);
                }
                Assert.Equal("A", (await svc.ExecuteAsync(op, "one", "ignored")).Result);
                break;
            default: throw new ArgumentException("Unknown scenario.");
        }
    }

    [Fact] public void UuidV7RoundTripsAndIsUnique()
    {
        var ids = Enumerable.Range(0, 10000).Select(_ => LabIds.New()).ToArray();
        Assert.Equal(ids.Length, ids.Distinct().Count());
        Assert.All(ids, id => { Assert.Equal('7', id.ToString("D")[14]); Assert.Equal(id, Guid.Parse(id.ToString("D"))); });
    }

    [SqlFact] public async Task RlsBlocksUnscopedAndCrossTenantSqlAndPolicyChanges()
    {
        await using var lab = await LabDatabase.Create(true);
        var a = await Fixtures.SeedTenant(lab);
        var b = await Fixtures.SeedTenant(lab);
        await using var connection = new SqlConnection(lab.Connection);
        await connection.OpenAsync();
        async Task<object?> Scalar(string text) {
            await using var cmd = connection.CreateCommand(); cmd.CommandText = text; return await cmd.ExecuteScalarAsync();
        }
        Assert.Equal(0, Convert.ToInt32(await Scalar("SELECT COUNT(*) FROM lab.Products")));
        await TenantSessionInterceptor.ConfigureAsync(connection, a.Tenant, default);
        Assert.Equal(0, Convert.ToInt32(await Scalar($"SELECT COUNT(*) FROM lab.Products WHERE TenantId='{b.Tenant}'")));
        Assert.Equal(0, Convert.ToInt32(await Scalar($"DELETE FROM lab.Products WHERE TenantId='{b.Tenant}'; SELECT @@ROWCOUNT;")));
        await Assert.ThrowsAsync<SqlException>(() => Scalar($"INSERT INTO lab.Companies(TenantId,Id,Name) VALUES('{b.Tenant}','{LabIds.New()}','bad')"));
        await Assert.ThrowsAsync<SqlException>(() => Scalar($"UPDATE lab.Companies SET TenantId='{b.Tenant}' WHERE Id='{a.Company}'"));
        await Assert.ThrowsAsync<SqlException>(() => Scalar("ALTER SECURITY POLICY tenantsec.TenantPolicy WITH (STATE=OFF)"));
        await Assert.ThrowsAsync<SqlException>(() => Scalar("ALTER FUNCTION tenantsec.allowed(@TenantId uniqueidentifier) RETURNS TABLE AS RETURN SELECT 1 AS x"));
        await Assert.ThrowsAsync<SqlException>(() => TenantSessionInterceptor.ConfigureAsync(connection, b.Tenant, default));
    }

    [SqlFact] public async Task FreshCredentialCanChooseSessionTenantAndPoolIsDisabled()
    {
        await using var lab = await LabDatabase.Create(true);
        var a = await Fixtures.SeedTenant(lab);
        var b = await Fixtures.SeedTenant(lab);
        Assert.False(new SqlConnectionStringBuilder(lab.Connection).Pooling);
        var adminOptions = new DbContextOptionsBuilder<TenantLabDbContext>().UseSqlServer(lab.AdminDatabase).Options;
        using (var admin = new TenantLabDbContext(adminOptions, new Scope(a.Tenant)))
            await Assert.ThrowsAsync<InvalidOperationException>(() => admin.ListProductsAsync());
        await using var first = new SqlConnection(lab.Connection);
        await first.OpenAsync();
        await TenantSessionInterceptor.ConfigureAsync(first, a.Tenant, default);
        await using var fresh = new SqlConnection(lab.Connection);
        await fresh.OpenAsync();
        // A credential with arbitrary SQL can select another tenant on a new connection.
        await TenantSessionInterceptor.ConfigureAsync(fresh, b.Tenant, default);
        await using var cmd = fresh.CreateCommand(); cmd.CommandText = "SELECT COUNT(*) FROM lab.Products";
        Assert.Equal(2, Convert.ToInt32(await cmd.ExecuteScalarAsync()));
    }

    [SqlFact] public async Task PooledConnectionResetAndSessionFailureAreObserved()
    {
        await using var lab = await LabDatabase.Create(true);
        var a = await Fixtures.SeedTenant(lab); var b = await Fixtures.SeedTenant(lab);
        var pooled = new SqlConnectionStringBuilder(lab.Connection) { Pooling = true, MaxPoolSize = 1, MinPoolSize = 0 }.ToString();
        async Task<int> Use(Guid tenant) {
            await using var c = new SqlConnection(pooled); await c.OpenAsync();
            await TenantSessionInterceptor.ConfigureAsync(c, tenant, default);
            await using var command = c.CreateCommand(); command.CommandText = "SELECT @@SPID";
            return Convert.ToInt32(await command.ExecuteScalarAsync());
        }
        Assert.Equal(await Use(a.Tenant), await Use(b.Tenant));
        using var db = lab.Context(a.Tenant);
        using var cancel = new CancellationTokenSource(); cancel.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => db.ListProductsAsync(cancel.Token));
        Assert.NotEmpty(await db.ListProductsAsync());
        SqlConnection.ClearPool(new SqlConnection(pooled));
    }

    [SqlFact] public async Task UnverifiedExternalOpenAndPoolingAreRejected()
    {
        await using var lab = await LabDatabase.Create(true);
        var a = await Fixtures.SeedTenant(lab);
        using var db = lab.Context(a.Tenant);
        await db.Database.GetDbConnection().OpenAsync();
        await Assert.ThrowsAsync<InvalidOperationException>(() => db.ListProductsAsync());
        var pooled = new SqlConnectionStringBuilder(lab.Connection) { Pooling = true }.ToString();
        var options = new DbContextOptionsBuilder<TenantLabDbContext>().UseSqlServer(pooled).Options;
        Assert.Throws<InvalidOperationException>(() => new TenantLabDbContext(options, new Scope(a.Tenant)));
    }

    [SqlFact] public async Task UniqueidentifierOrderingDiffersFromUuidTimeOrder()
    {
        await using var lab = await LabDatabase.Create(true);
        var older = Guid.Parse("018f0000-0000-7000-8000-ffffffffffff");
        var newer = Guid.Parse("018f0000-0001-7000-8000-000000000000");
        Assert.True(older.CompareTo(newer) < 0);
        await using var connection = new SqlConnection(lab.Connection); await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT CASE WHEN @older < @newer THEN 1 ELSE 0 END;";
        command.Parameters.AddWithValue("@older", older); command.Parameters.AddWithValue("@newer", newer);
        Assert.Equal(0, Convert.ToInt32(await command.ExecuteScalarAsync()));
    }

    private sealed class AuditProbe : ITenantPersistenceAudit
    {
        public List<TenantPersistenceSignal> Signals { get; } = [];
        public void Record(TenantPersistenceSignal signal) => Signals.Add(signal);
    }

    [Fact] public async Task OwnershipAndIntegrityFailuresAreAuditedWithoutPayload()
    {
        await using var lab = await LabDatabase.Create(false);
        var a = await Fixtures.SeedTenant(lab); var b = await Fixtures.SeedTenant(lab);
        var audit = new AuditProbe();
        var options = new DbContextOptionsBuilder<TenantLabDbContext>().UseSqlite(lab.Connection).Options;
        using (var db = new TenantLabDbContext(options, new Scope(a.Tenant), audit)) {
            db.Add(new Product { TenantId = b.Tenant, Id = LabIds.New(), CompanyId = b.Company, Sku = "bad" });
            await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
        }
        using (var db = new TenantLabDbContext(options, new Scope(a.Tenant), audit)) {
            db.Add(new Product { TenantId = a.Tenant, Id = LabIds.New(), CompanyId = b.Company, Sku = "bad" });
            await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        }
        Assert.Equal([TenantPersistenceSignal.OwnershipDenied, TenantPersistenceSignal.IntegrityFailed], audit.Signals);
    }

    [SqlFact] public async Task UnsafeSqlIdentityFailsClosedAndIsAudited()
    {
        await using var lab = await LabDatabase.Create(true);
        var a = await Fixtures.SeedTenant(lab);
        var audit = new AuditProbe();
        var cs = new SqlConnectionStringBuilder(lab.AdminDatabase) { Pooling = false, ConnectRetryCount = 0, MultipleActiveResultSets = false }.ToString();
        var options = new DbContextOptionsBuilder<TenantLabDbContext>().UseSqlServer(cs).Options;
        using var db = new TenantLabDbContext(options, new Scope(a.Tenant), audit);
        await Assert.ThrowsAsync<InvalidOperationException>(() => db.ListProductsAsync());
        Assert.Equal([TenantPersistenceSignal.SessionFailed], audit.Signals);
    }

    [SqlFact] public async Task SelectiveRecovery() => await RecoveryProof.Run();

    [Fact] public async Task BenchmarkSqlite() => await Benchmark(false);
    [SqlFact] public async Task BenchmarkSqlServer() => await Benchmark(true);
    private async Task Benchmark(bool sql)
    {
        await using var lab = await LabDatabase.Create(sql);
        var a = await Fixtures.SeedTenant(lab); var b = await Fixtures.SeedTenant(lab);
        var measurements = new List<object>();
        foreach (var version in new[] { 4, 7 }) {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var ids = Enumerable.Range(0, 10000).Select(_ => version == 7 ? Guid.CreateVersion7() : Guid.NewGuid()).ToArray();
            clock.Stop();
            measurements.Add(new { operation = "uuid-generation", version, count = ids.Length, unique = ids.Distinct().Count(), elapsedMs = clock.Elapsed.TotalMilliseconds });
        }
        var session = await LabMeasurements.SessionSetup(lab, a.Tenant);
        measurements.Add(new { operation = "open-and-session", samples = session.Length,
            p50 = session[9], p95 = session[18], p99 = session[19] });
        measurements.Add(new { operation = "execution-plan", plan = await LabMeasurements.Plan(lab, a.Tenant, a.Product) });
        using (var txDb = lab.Context(a.Tenant)) {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            await using var tx = await txDb.Database.BeginTransactionAsync();
            txDb.Add(new Product { TenantId = a.Tenant, Id = LabIds.New(), CompanyId = a.Company, Sku = "transaction" });
            await txDb.SaveChangesAsync(); await tx.CommitAsync(); clock.Stop();
            measurements.Add(new { operation = "transaction", elapsedMs = clock.Elapsed.TotalMilliseconds });
        }
        foreach (var size in new[] { 100, 1000 }) {
            using (var db = lab.Context(a.Tenant)) {
                db.AddRange(Enumerable.Range(0, size).Select(i => new Product { TenantId = a.Tenant,
                    Id = LabIds.New(), CompanyId = a.Company, Sku = "bench-" + size + "-" + i }));
                var insert = System.Diagnostics.Stopwatch.StartNew(); await db.SaveChangesAsync(); insert.Stop();
                measurements.Add(new { operation = "insert", records = size, elapsedMs = insert.Elapsed.TotalMilliseconds });
            }
            var times = new System.Collections.Concurrent.ConcurrentBag<double>();
            var wall = System.Diagnostics.Stopwatch.StartNew();
            await Parallel.ForEachAsync(Enumerable.Range(0, 40), new ParallelOptions { MaxDegreeOfParallelism = 4 }, async (i, ct) => {
                using var db = lab.Context(i % 2 == 0 ? a.Tenant : b.Tenant);
                var sw = System.Diagnostics.Stopwatch.StartNew();
                await db.FindProductAsync(i % 2 == 0 ? a.Product : b.Product, ct);
                times.Add(sw.Elapsed.TotalMilliseconds);
            });
            wall.Stop();
            var sorted = times.Order().ToArray();
            double P(double p) => sorted[(int)Math.Ceiling(p * sorted.Length) - 1];
            measurements.Add(new { operation = "indexed-filtered-read", records = size, tenants = 2, concurrency = 4,
                samples = sorted.Length, p50 = P(.5), p95 = P(.95), p99 = P(.99),
                throughput = sorted.Length / wall.Elapsed.TotalSeconds, errors = 0 });
        }
        var json = JsonSerializer.Serialize(new { provider = sql ? "sqlserver" : "sqlite", cpu = Environment.ProcessorCount,
            memoryAvailable = GC.GetGCMemoryInfo().TotalAvailableMemoryBytes, measurements });
        output.WriteLine(json);
        var path = Environment.GetEnvironmentVariable("TENANT_LAB_BENCHMARK_PATH");
        if (!string.IsNullOrWhiteSpace(path)) {
            Directory.CreateDirectory(path);
            await File.WriteAllTextAsync(Path.Combine(path, sql ? "sqlserver.json" : "sqlite.json"), json);
        }
    }
}
