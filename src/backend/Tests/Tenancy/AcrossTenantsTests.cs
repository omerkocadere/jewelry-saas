using KuyumSmart.Application.Common.Extensions;
using KuyumSmart.Application.Common.Interfaces;
using KuyumSmart.Application.Common.Tenancy;
using KuyumSmart.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;

namespace KuyumSmart.Tests.Tenancy;

/// <summary>
/// <c>AcrossTenants()</c> is the one read that crosses tenants, and only the platform may make it: a tenant's request
/// or an unscoped one is refused before any SQL is built. <c>WithinScope()</c>, for a read the platform and a tenant
/// share, is <c>AcrossTenants()</c> in the platform's scope and the set as its filter reads it in any other.
/// </summary>
[Collection(SqlServerCollection.Name)]
public class AcrossTenantsTests(SqlServerFixture fixture)
{
    [Theory]
    [InlineData(DataScopeKind.Tenant)]
    [InlineData(DataScopeKind.None)]
    public void AcrossTenants_outside_platform_throws(DataScopeKind kind)
    {
        using var db = ModelOnlyContext.Create(kind is DataScopeKind.Tenant ? DataScope.Tenant(1) : DataScope.None);

        var refused = Assert.Throws<InvalidOperationException>(() => db.Products.AcrossTenants());

        Assert.Equal("A cross-tenant read needs the platform scope", refused.Message);
    }

    /// <summary>The accounts, which the context hands Application as <c>IQueryable&lt;IUser&gt;</c>, are refused alike.</summary>
    [Theory]
    [InlineData(DataScopeKind.Tenant)]
    [InlineData(DataScopeKind.None)]
    public void AcrossTenants_over_the_accounts_outside_platform_throws(DataScopeKind kind)
    {
        using var db = ModelOnlyContext.Create(kind is DataScopeKind.Tenant ? DataScope.Tenant(1) : DataScope.None);

        var refused = Assert.Throws<InvalidOperationException>(() => ((IApplicationDbContext)db).Users.AcrossTenants());

        Assert.Equal("A cross-tenant read needs the platform scope", refused.Message);
    }

    /// <summary>A query over the accounts is not the set: it cannot say whose context it belongs to.</summary>
    [Fact]
    public void AcrossTenants_over_a_query_of_the_accounts_throws()
    {
        using var db = ModelOnlyContext.Create(DataScope.Platform);

        Assert.Throws<InvalidOperationException>(() =>
            ((IApplicationDbContext)db).Users.Where(u => u.TenantId == 1).AcrossTenants()
        );
    }

    /// <summary>Outside the platform it is the set itself, the accounts included: the same SQL, the filter on.</summary>
    [Theory]
    [InlineData(DataScopeKind.Tenant)]
    [InlineData(DataScopeKind.None)]
    public void WithinScope_outside_platform_is_the_set_as_its_filter_reads_it(DataScopeKind kind)
    {
        using var db = ModelOnlyContext.Create(kind is DataScopeKind.Tenant ? DataScope.Tenant(1) : DataScope.None);
        var users = ((IApplicationDbContext)db).Users;

        Assert.Equal(db.Products.ToQueryString(), db.Products.WithinScope().ToQueryString());
        Assert.Equal(users.ToQueryString(), users.WithinScope().ToQueryString());
    }

    /// <summary>In the platform it is <c>AcrossTenants()</c>, the accounts included.</summary>
    [Fact]
    public void WithinScope_in_platform_is_AcrossTenants()
    {
        using var db = ModelOnlyContext.Create(DataScope.Platform);
        var users = ((IApplicationDbContext)db).Users;

        Assert.Equal(db.Products.AcrossTenants().ToQueryString(), db.Products.WithinScope().ToQueryString());
        Assert.Equal(users.AcrossTenants().ToQueryString(), users.WithinScope().ToQueryString());
    }

    /// <summary>
    /// A tenant reads its own pieces, the platform every tenant's, and an unscoped read what the set's filter gives it.
    /// </summary>
    [RequiresDockerFact]
    public async Task WithinScope_reads_a_tenants_own_rows_and_the_platform_every_tenants()
    {
        var tenant = await TenantSeed.TenantAsync(fixture);
        var other = await TenantSeed.TenantAsync(fixture);
        try
        {
            var mine = await TenantSeed.ProductsAsync(fixture, tenant, 2);
            var theirs = await TenantSeed.ProductsAsync(fixture, other, 1);
            int[] asked = [.. mine, .. theirs];

            async Task<List<int>> ReadAsync(DataScope scope, bool within)
            {
                await using var db = fixture.CreateContext(scope);
                var set = within ? db.Products.WithinScope() : db.Products;
                return [.. (await set.Where(p => asked.Contains(p.Id)).Select(p => p.Id).ToListAsync()).Order()];
            }

            Assert.Equal(mine.Order(), await ReadAsync(DataScope.Tenant(tenant), within: true));
            Assert.Equal(asked.Order(), await ReadAsync(DataScope.Platform, within: true));
            Assert.Equal(await ReadAsync(DataScope.None, within: false), await ReadAsync(DataScope.None, within: true));
        }
        finally
        {
            await TenantSeed.ClearShelvesAsync(fixture, tenant, other);
        }
    }

    /// <summary>It lifts the tenant filter by name and nothing else: a binned piece stays in the bin.</summary>
    [RequiresDockerFact]
    public async Task AcrossTenants_in_platform_reads_every_tenant_and_keeps_soft_delete()
    {
        var tenant = await TenantSeed.TenantAsync(fixture);
        var other = await TenantSeed.TenantAsync(fixture);
        try
        {
            var mine = await TenantSeed.ProductsAsync(fixture, tenant, 2);
            var theirs = await TenantSeed.ProductsAsync(fixture, other, 1);
            await using (var seed = fixture.CreateContext())
                await seed
                    .Products.IgnoreQueryFilters()
                    .Where(p => p.Id == mine[1])
                    .ExecuteUpdateAsync(set => set.SetProperty(p => p.IsDeleted, true));

            await using var db = fixture.CreateContext(DataScope.Platform);
            int[] asked = [.. mine, .. theirs];
            var read = await db
                .Products.AcrossTenants()
                .Where(p => asked.Contains(p.Id))
                .Select(p => p.Id)
                .ToListAsync();

            Assert.Equal([mine[0], theirs[0]], read.Order());
        }
        finally
        {
            await TenantSeed.ClearShelvesAsync(fixture, tenant, other);
        }
    }
}
