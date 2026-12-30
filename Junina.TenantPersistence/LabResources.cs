using Microsoft.EntityFrameworkCore;

namespace Junina.TenantPersistence;

public enum LabResourceKind { Tenant, Company, Establishment, Event, Product, Inventory, CashRegister }
public sealed record LabResource(LabResourceKind Kind, Guid Id, Guid TenantId,
    Guid? CompanyId = null, Guid? EstablishmentId = null, Guid? EventId = null);

public sealed partial class TenantLabDbContext
{
    public Task<List<LabResource>> ListScopesAsync(CancellationToken ct) => ReadAsync(async () =>
    {
        var result = await Tenants.AsNoTracking().Select(x => new LabResource(LabResourceKind.Tenant, x.TenantId, x.TenantId)).ToListAsync(ct);
        result.AddRange(await Companies.AsNoTracking().Select(x => new LabResource(LabResourceKind.Company, x.Id, x.TenantId, x.Id)).ToListAsync(ct));
        result.AddRange(await Establishments.AsNoTracking().Select(x => new LabResource(LabResourceKind.Establishment, x.Id, x.TenantId, x.CompanyId, x.Id)).ToListAsync(ct));
        result.AddRange(await Events.AsNoTracking().Select(x => new LabResource(LabResourceKind.Event, x.Id, x.TenantId, x.CompanyId, x.EstablishmentId, x.Id)).ToListAsync(ct));
        return result;
    });
    // The caller supplies only a locator. Ownership and ancestry come from tenant-filtered rows.
    public Task<LabResource?> DescribeAsync(LabResourceKind kind, Guid id, CancellationToken ct = default) =>
        ReadAsync(async () => kind switch
        {
            LabResourceKind.Tenant => await Tenants.AsNoTracking().Where(x => x.TenantId == id)
                .Select(x => new LabResource(kind, x.TenantId, x.TenantId)).SingleOrDefaultAsync(ct),
            LabResourceKind.Company => await Companies.AsNoTracking().Where(x => x.Id == id)
                .Select(x => new LabResource(kind, x.Id, x.TenantId, x.Id)).SingleOrDefaultAsync(ct),
            LabResourceKind.Establishment => await Establishments.AsNoTracking().Where(x => x.Id == id)
                .Select(x => new LabResource(kind, x.Id, x.TenantId, x.CompanyId, x.Id)).SingleOrDefaultAsync(ct),
            LabResourceKind.Event => await Events.AsNoTracking().Where(x => x.Id == id)
                .Select(x => new LabResource(kind, x.Id, x.TenantId, x.CompanyId, x.EstablishmentId, x.Id)).SingleOrDefaultAsync(ct),
            LabResourceKind.Product => await Products.AsNoTracking().Where(x => x.Id == id)
                .Select(x => new LabResource(kind, x.Id, x.TenantId, x.CompanyId)).SingleOrDefaultAsync(ct),
            LabResourceKind.Inventory => await Stocks.AsNoTracking().Where(x => x.Id == id)
                .Select(x => new LabResource(kind, x.Id, x.TenantId, x.CompanyId, x.EstablishmentId)).SingleOrDefaultAsync(ct),
            _ => null
        });

    public async Task<Guid?> CreateProductAsync(Guid company, string sku, Func<CancellationToken, Task<bool>> revalidate, CancellationToken ct)
    {
        await using var tx = await Database.BeginTransactionAsync(ct);
        try
        {
            var id = LabIds.New();
            Products.Add(new Product { TenantId = TenantId, Id = id, CompanyId = company, Sku = sku });
            await SaveChangesAsync(ct);
            if (!await revalidate(ct))
            {
                await tx.RollbackAsync(ct);
                ChangeTracker.Clear();
                return null;
            }
            await tx.CommitAsync(ct);
            return id;
        }
        catch { await tx.RollbackAsync(CancellationToken.None); throw; }
    }
}
