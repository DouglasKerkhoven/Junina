using System.Data.Common;
using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Junina.TenantPersistence;

public sealed partial class TenantLabDbContext : DbContext
{
    private readonly ITenantPersistenceAudit? audit;
    internal void Record(TenantPersistenceSignal signal)
    {
        try { audit?.Record(signal); } catch (Exception) { /* Audit must not expose or alter the operation. */ }
    }
    private void DenyOwnership()
    {
        Record(TenantPersistenceSignal.OwnershipDenied);
        throw new InvalidOperationException("Tenant ownership mismatch.");
    }
    public Guid TenantId { get; }
    internal enum CommandMode { None, Read, Save }
    internal CommandMode Mode { get; private set; }
    internal Guid VerifiedSqlConnectionId { get; set; }
    public TenantLabDbContext(DbContextOptions<TenantLabDbContext> options, ITenantOperationScope scope, ITenantPersistenceAudit? audit = null) : base(options)
    {
        this.audit = audit;
        foreach (var extension in options.Extensions.OfType<RelationalOptionsExtension>())
        {
            if (extension.GetType().Name != "SqlServerOptionsExtension") continue;
            if (extension.Connection is not null) throw new InvalidOperationException("External SQL connections are prohibited.");
            var cs = new SqlConnectionStringBuilder(extension.ConnectionString);
            if (cs.Pooling || cs.MultipleActiveResultSets || cs.ConnectRetryCount != 0) throw new InvalidOperationException("SQL pooling, MARS and automatic reconnect must be disabled.");
        }
        TenantId = scope.TenantId;
        if (TenantId == Guid.Empty) throw new InvalidOperationException("A validated tenant scope is required.");
    }
    public DbSet<LabTenant> Tenants => Set<LabTenant>();
    public DbSet<Company> Companies => Set<Company>();
    public DbSet<Establishment> Establishments => Set<Establishment>();
    public DbSet<Product> Products => Set<Product>();
    public DbSet<Stock> Stocks => Set<Stock>();
    public DbSet<LabEvent> Events => Set<LabEvent>();
    public DbSet<Sale> Sales => Set<Sale>();
    public DbSet<SaleItem> SaleItems => Set<SaleItem>();
    public DbSet<Payment> Payments => Set<Payment>();
    public DbSet<LabIdempotency> Idempotency => Set<LabIdempotency>();

    protected override void OnConfiguring(DbContextOptionsBuilder options)
    {
        options.AddInterceptors(CommandGuard.Instance, QueryGuard.Instance);
        options.AddInterceptors(new TenantSessionInterceptor());
    }

    protected override void OnModelCreating(ModelBuilder b)
    {
        void Table<T>(string name) where T : class, ITenantRow
        {
            var e = b.Entity<T>();
            if (Database.IsSqlServer()) e.ToTable(name, "lab"); else e.ToTable(name);
            e.HasQueryFilter(x => x.TenantId == TenantId);
            e.Property(x => x.TenantId).ValueGeneratedNever();
        }
        void Row<T>(string name) where T : class, ILabRow
        {
            Table<T>(name);
            b.Entity<T>().HasKey(x => new { x.TenantId, x.Id });
            b.Entity<T>().Property(x => x.Id).ValueGeneratedNever();
            b.Entity<T>().HasOne<LabTenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        }
        Table<LabTenant>("Tenants");
        b.Entity<LabTenant>().HasKey(x => x.TenantId);
        Row<Company>("Companies"); Row<Establishment>("Establishments"); Row<Product>("Products");
        Row<Stock>("Stocks"); Row<LabEvent>("Events"); Row<Sale>("Sales"); Row<SaleItem>("SaleItems");
        Row<Payment>("Payments"); Row<LabIdempotency>("Idempotency");
        b.Entity<Company>().Property(x => x.Name).HasMaxLength(100);
        b.Entity<Establishment>().Property(x => x.Name).HasMaxLength(100);
        b.Entity<Product>().Property(x => x.Sku).HasMaxLength(64);
        b.Entity<LabEvent>().Property(x => x.Name).HasMaxLength(100);
        b.Entity<LabTenant>().Property(x => x.Name).HasMaxLength(100);
        b.Entity<LabIdempotency>().Property(x => x.Operation).HasMaxLength(64);
        b.Entity<LabIdempotency>().Property(x => x.PayloadHash).HasMaxLength(64);
        b.Entity<LabIdempotency>().Property(x => x.Result).HasMaxLength(2048);
        b.Entity<Payment>().Property(x => x.Amount).HasPrecision(18, 2);
        b.Entity<Establishment>().HasAlternateKey(x => new { x.TenantId, x.CompanyId, x.Id });
        b.Entity<Product>().HasAlternateKey(x => new { x.TenantId, x.CompanyId, x.Id });
        b.Entity<LabEvent>().HasAlternateKey(x => new { x.TenantId, x.CompanyId, x.EstablishmentId, x.Id });
        b.Entity<Sale>().HasAlternateKey(x => new { x.TenantId, x.CompanyId, x.Id });
        b.Entity<Establishment>().HasOne<Company>().WithMany().HasForeignKey(x => new { x.TenantId, x.CompanyId }).OnDelete(DeleteBehavior.Restrict);
        b.Entity<Product>().HasOne<Company>().WithMany().HasForeignKey(x => new { x.TenantId, x.CompanyId }).OnDelete(DeleteBehavior.Restrict);
        b.Entity<LabEvent>().HasOne<Establishment>().WithMany().HasForeignKey(x => new { x.TenantId, x.CompanyId, x.EstablishmentId })
            .HasPrincipalKey(x => new { x.TenantId, x.CompanyId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        b.Entity<Sale>().HasOne<Establishment>().WithMany().HasForeignKey(x => new { x.TenantId, x.CompanyId, x.EstablishmentId })
            .HasPrincipalKey(x => new { x.TenantId, x.CompanyId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        b.Entity<Sale>().HasOne<LabEvent>().WithMany().HasForeignKey(x => new { x.TenantId, x.CompanyId, x.EstablishmentId, x.EventId })
            .HasPrincipalKey(x => new { x.TenantId, x.CompanyId, x.EstablishmentId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        b.Entity<Stock>().HasOne<Establishment>().WithMany().HasForeignKey(x => new { x.TenantId, x.CompanyId, x.EstablishmentId })
            .HasPrincipalKey(x => new { x.TenantId, x.CompanyId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        b.Entity<Stock>().HasOne<Product>().WithMany().HasForeignKey(x => new { x.TenantId, x.CompanyId, x.ProductId })
            .HasPrincipalKey(x => new { x.TenantId, x.CompanyId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        b.Entity<Stock>().HasIndex(x => new { x.TenantId, x.EstablishmentId, x.ProductId }).IsUnique();
        b.Entity<Product>().HasIndex(x => new { x.TenantId, x.CompanyId, x.Sku }).IsUnique();
        b.Entity<SaleItem>().HasOne<Sale>().WithMany().HasForeignKey(x => new { x.TenantId, x.CompanyId, x.SaleId })
            .HasPrincipalKey(x => new { x.TenantId, x.CompanyId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        b.Entity<SaleItem>().HasOne<Product>().WithMany().HasForeignKey(x => new { x.TenantId, x.CompanyId, x.ProductId })
            .HasPrincipalKey(x => new { x.TenantId, x.CompanyId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        b.Entity<Payment>().HasOne<Sale>().WithMany().HasForeignKey(x => new { x.TenantId, x.CompanyId, x.SaleId })
            .HasPrincipalKey(x => new { x.TenantId, x.CompanyId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        b.Entity<LabIdempotency>().HasOne<Establishment>().WithMany().HasForeignKey(x => new { x.TenantId, x.CompanyId, x.EstablishmentId })
            .HasPrincipalKey(x => new { x.TenantId, x.CompanyId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        b.Entity<LabIdempotency>().HasIndex(x => new { x.TenantId, x.EstablishmentId, x.OwnerId, x.DeviceScope, x.Operation, x.Key }).IsUnique();
        b.Entity<Stock>().ToTable(t => t.HasCheckConstraint("CK_Stocks_Quantity", "Quantity >= 0"));
        b.Entity<SaleItem>().ToTable(t => t.HasCheckConstraint("CK_SaleItems_Quantity", "Quantity > 0"));
        b.Entity<Payment>().ToTable(t => t.HasCheckConstraint("CK_Payments_Amount", "Amount > 0"));
    }

    private IDisposable Enter(CommandMode mode)
    {
        if (Mode != CommandMode.None) throw new InvalidOperationException("Concurrent use of a context is forbidden.");
        Mode = mode;
        return new Lease(this);
    }
    private sealed class Lease(TenantLabDbContext db) : IDisposable
    {
        public void Dispose() => db.Mode = CommandMode.None;
    }
    internal async Task<T> ReadAsync<T>(Func<Task<T>> query)
    {
        using var lease = Enter(CommandMode.Read);
        return await query();
    }
    private void ValidateWrites()
    {
        foreach (var entry in ChangeTracker.Entries<ITenantRow>())
        {
            if (entry.State == EntityState.Added)
            {
                if (entry.Entity.TenantId == Guid.Empty) entry.Property(x => x.TenantId).CurrentValue = TenantId;
                if (entry.Entity.TenantId != TenantId) DenyOwnership();
            }
            else if (entry.State is EntityState.Modified or EntityState.Deleted)
            {
                var property = entry.Property(x => x.TenantId);
                if (entry.Entity.TenantId != TenantId || property.OriginalValue != TenantId || property.IsModified)
                    DenyOwnership();
            }
        }
    }
    private void ObserveIntegrity(DbUpdateException error)
    {
        if (error.InnerException is SqlException { Number: 547 or 2601 or 2627 } ||
            error.InnerException is Microsoft.Data.Sqlite.SqliteException { SqliteErrorCode: 19 })
            Record(TenantPersistenceSignal.IntegrityFailed);
    }
    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        ValidateWrites();
        using var lease = Enter(CommandMode.Save);
        try { return base.SaveChanges(acceptAllChangesOnSuccess); }
        catch (DbUpdateException e) { ObserveIntegrity(e); throw; }
    }
    public override async Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        ValidateWrites();
        using var lease = Enter(CommandMode.Save);
        try { return await base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken); }
        catch (DbUpdateException e) { ObserveIntegrity(e); throw; }
    }
    public Task<List<Product>> ListProductsAsync(CancellationToken ct = default) =>
        ReadAsync(() => Products.AsNoTracking().OrderBy(x => x.Sku).ToListAsync(ct));
    public Task<Product?> FindProductAsync(Guid id, CancellationToken ct = default) =>
        ReadAsync(() => Products.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct));
}

// Guardrails for accidental application bypasses. Direct ADO access remains outside this boundary.
internal sealed class CommandGuard : DbCommandInterceptor
{
    internal static readonly CommandGuard Instance = new();
    private static void Check(DbCommand command, CommandEventData data, bool nonQuery)
    {
        if (data.Context is not TenantLabDbContext db || db.Mode == TenantLabDbContext.CommandMode.None ||
            (command.Connection is SqlConnection sql && (db.VerifiedSqlConnectionId == Guid.Empty ||
                db.VerifiedSqlConnectionId != sql.ClientConnectionId)) ||
            (nonQuery && db.Mode != TenantLabDbContext.CommandMode.Save))
            throw new InvalidOperationException("Use the scoped persistence operations.");
    }
    public override InterceptionResult<DbDataReader> ReaderExecuting(DbCommand c, CommandEventData d, InterceptionResult<DbDataReader> r) { Check(c, d, false); return r; }
    public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand c, CommandEventData d, InterceptionResult<DbDataReader> r, CancellationToken ct = default) { Check(c, d, false); return ValueTask.FromResult(r); }
    public override InterceptionResult<object> ScalarExecuting(DbCommand c, CommandEventData d, InterceptionResult<object> r) { Check(c, d, false); return r; }
    public override ValueTask<InterceptionResult<object>> ScalarExecutingAsync(DbCommand c, CommandEventData d, InterceptionResult<object> r, CancellationToken ct = default) { Check(c, d, false); return ValueTask.FromResult(r); }
    public override InterceptionResult<int> NonQueryExecuting(DbCommand c, CommandEventData d, InterceptionResult<int> r) { Check(c, d, true); return r; }
    public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(DbCommand c, CommandEventData d, InterceptionResult<int> r, CancellationToken ct = default) { Check(c, d, true); return ValueTask.FromResult(r); }
}

internal sealed class QueryGuard : IQueryExpressionInterceptor
{
    internal static readonly QueryGuard Instance = new();
    public Expression QueryCompilationStarting(Expression expression, QueryExpressionEventData eventData)
    {
        new Visitor().Visit(expression);
        return expression;
    }
    private sealed class Visitor : ExpressionVisitor
    {
        protected override Expression VisitExtension(Expression node)
        {
            if ((node.GetType().Name.Contains("FromSql", StringComparison.Ordinal) || node.GetType().Name.Contains("SqlQuery", StringComparison.Ordinal)))
                throw new InvalidOperationException("Raw SQL is prohibited in tenant queries.");
            return base.VisitExtension(node);
        }
        protected override Expression VisitMethodCall(MethodCallExpression node)
        {
            if (node.Method.Name is "IgnoreQueryFilters" or "FromSql" or "FromSqlRaw" or "FromSqlInterpolated"
                or "SqlQuery" or "SqlQueryRaw" or "SqlQueryInterpolated"
                or "ExecuteUpdate" or "ExecuteUpdateAsync" or "ExecuteDelete" or "ExecuteDeleteAsync")
                throw new InvalidOperationException("Unscoped query operations are prohibited.");
            return base.VisitMethodCall(node);
        }
    }
}
