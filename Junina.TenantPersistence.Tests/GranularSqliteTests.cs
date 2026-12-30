using Xunit;

namespace Junina.TenantPersistence.Tests;

public sealed class GranularSqliteTests
{
    [Fact] public async Task ScopedDescriptorsAndRevokedCommitUseRealSqlite()
    {
        await using var lab = await LabDatabase.Create(false);
        var a = await Fixtures.SeedTenant(lab); var b = await Fixtures.SeedTenant(lab);
        using var db = lab.Context(a.Tenant);
        var scopes = await db.ListScopesAsync(default);
        Assert.All(scopes, x => Assert.Equal(a.Tenant, x.TenantId));
        Assert.DoesNotContain(scopes, x => x.Id == b.Company);
        Assert.Null(await db.DescribeAsync(LabResourceKind.Product, b.Product));
        var product = await db.CreateProductAsync(a.Company, "rollback", _ => Task.FromResult(false), default);
        Assert.Null(product);
        Assert.DoesNotContain(await db.ListProductsAsync(), x => x.Sku == "rollback");
        Assert.NotNull(await db.CreateProductAsync(a.Company, "allowed", _ => Task.FromResult(true), default));
        Assert.Contains(await db.ListProductsAsync(), x => x.Sku == "allowed");
    }
}
