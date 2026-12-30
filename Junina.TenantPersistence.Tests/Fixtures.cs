using Junina.TenantPersistence;

namespace Junina.TenantPersistence.Tests;

internal sealed record Seed(Guid Tenant, Guid Company, Guid Establishment, Guid Product, Guid Sale, Guid OtherCompany,
    Guid OtherEstablishment, Guid OtherProduct);
internal static class Fixtures
{
    public static async Task<Seed> SeedTenant(LabDatabase lab)
    {
        var s = new Seed(LabIds.New(), LabIds.New(), LabIds.New(), LabIds.New(), LabIds.New(),
            LabIds.New(), LabIds.New(), LabIds.New());
        using var db = lab.Context(s.Tenant);
        db.Add(new LabTenant { TenantId = s.Tenant, Name = "synthetic" });
        db.AddRange(new Company { TenantId = s.Tenant, Id = s.Company, Name = "C1" },
            new Company { TenantId = s.Tenant, Id = s.OtherCompany, Name = "C2" });
        db.AddRange(new Establishment { TenantId = s.Tenant, Id = s.Establishment, CompanyId = s.Company, Name = "E1" },
            new Establishment { TenantId = s.Tenant, Id = s.OtherEstablishment, CompanyId = s.OtherCompany, Name = "E2" });
        db.AddRange(new Product { TenantId = s.Tenant, Id = s.Product, CompanyId = s.Company, Sku = "P1" },
            new Product { TenantId = s.Tenant, Id = s.OtherProduct, CompanyId = s.OtherCompany, Sku = "P2" });
        db.Add(new Stock { TenantId = s.Tenant, Id = LabIds.New(), CompanyId = s.Company, EstablishmentId = s.Establishment, ProductId = s.Product, Quantity = 10 });
        db.Add(new Sale { TenantId = s.Tenant, Id = s.Sale, CompanyId = s.Company, EstablishmentId = s.Establishment });
        db.Add(new SaleItem { TenantId = s.Tenant, Id = LabIds.New(), CompanyId = s.Company, SaleId = s.Sale, ProductId = s.Product, Quantity = 1 });
        db.Add(new Payment { TenantId = s.Tenant, Id = LabIds.New(), CompanyId = s.Company, SaleId = s.Sale, Amount = 1 });
        await db.SaveChangesAsync();
        return s;
    }
}
