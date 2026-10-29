using KuyumSmart.Application.Common.Extensions;
using KuyumSmart.Application.Common.Interfaces;
using KuyumSmart.Application.Common.Tenancy;
using KuyumSmart.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;

namespace KuyumSmart.Tests.Tenancy;

/// <summary>
/// <c>AcrossShops()</c> is the one read that crosses shops, and only the platform may make it: a shop's request or an
/// unscoped one is refused before any SQL is built.
/// </summary>
[Collection(SqlServerCollection.Name)]
public class AcrossShopsTests(SqlServerFixture fixture)
{
    [Theory]
    [InlineData(DataScopeKind.Shop)]
    [InlineData(DataScopeKind.None)]
    public void AcrossShops_outside_platform_throws(DataScopeKind kind)
    {
        using var db = ModelOnlyContext.Create(kind is DataScopeKind.Shop ? DataScope.Shop(1) : DataScope.None);

        var refused = Assert.Throws<InvalidOperationException>(() => db.Products.AcrossShops());

        Assert.Equal("A cross-shop read needs the platform scope", refused.Message);
    }

    /// <summary>The accounts, which the context hands Application as <c>IQueryable&lt;IUser&gt;</c>, are refused alike.</summary>
    [Theory]
    [InlineData(DataScopeKind.Shop)]
    [InlineData(DataScopeKind.None)]
    public void AcrossShops_over_the_accounts_outside_platform_throws(DataScopeKind kind)
    {
        using var db = ModelOnlyContext.Create(kind is DataScopeKind.Shop ? DataScope.Shop(1) : DataScope.None);

        var refused = Assert.Throws<InvalidOperationException>(() => ((IApplicationDbContext)db).Users.AcrossShops());

        Assert.Equal("A cross-shop read needs the platform scope", refused.Message);
    }

    /// <summary>A query over the accounts is not the set: it cannot say whose context it belongs to.</summary>
    [Fact]
    public void AcrossShops_over_a_query_of_the_accounts_throws()
    {
        using var db = ModelOnlyContext.Create(DataScope.Platform);

        Assert.Throws<InvalidOperationException>(() =>
            ((IApplicationDbContext)db).Users.Where(u => u.TenantId == 1).AcrossShops()
        );
    }

    /// <summary>It lifts the tenant filter by name and nothing else: a binned piece stays in the bin.</summary>
    [RequiresDockerFact]
    public async Task AcrossShops_in_platform_reads_every_shop_and_keeps_soft_delete()
    {
        var shop = await ShopSeed.ShopAsync(fixture);
        var other = await ShopSeed.ShopAsync(fixture);
        try
        {
            var mine = await ShopSeed.ProductsAsync(fixture, shop, 2);
            var theirs = await ShopSeed.ProductsAsync(fixture, other, 1);
            await using (var seed = fixture.CreateContext())
                await seed
                    .Products.IgnoreQueryFilters()
                    .Where(p => p.Id == mine[1])
                    .ExecuteUpdateAsync(set => set.SetProperty(p => p.IsDeleted, true));

            await using var db = fixture.CreateContext(DataScope.Platform);
            int[] asked = [.. mine, .. theirs];
            var read = await db.Products.AcrossShops().Where(p => asked.Contains(p.Id)).Select(p => p.Id).ToListAsync();

            Assert.Equal([mine[0], theirs[0]], read.Order());
        }
        finally
        {
            await ShopSeed.ClearShelvesAsync(fixture, shop, other);
        }
    }
}
