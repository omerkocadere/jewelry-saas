using KuyumSmart.Application.Common.Interfaces;
using KuyumSmart.Application.Common.Interfaces.Authentication;
using KuyumSmart.Application.Common.Interfaces.Tenancy;
using KuyumSmart.Application.Common.Tenancy;
using KuyumSmart.Domain.Stores;
using KuyumSmart.Infrastructure.Tenancy;
using KuyumSmart.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace KuyumSmart.Tests.Tenancy;

/// <summary>
/// Whose rows a unit of work may touch is one value, set once: by the request pipeline for a request, by the
/// runner for work that opens a scope of its own.
/// </summary>
[Collection(SqlServerCollection.Name)]
public class DataScopeTests(SqlServerFixture fixture)
{
    /// <summary>Work that reads before anything named its scope is a path that skipped the pipeline or the runner.</summary>
    [Fact]
    public void Reading_an_unset_scope_throws()
    {
        var unset = Assert.Throws<InvalidOperationException>(() => new DataScopeHolder().Current);

        Assert.Equal(
            "No data scope: set it in the request pipeline or run the work through IDataScopeRunner",
            unset.Message
        );
    }

    /// <summary>A read that threw acted on nothing: the pipeline or the runner can still set the scope after it.</summary>
    [Fact]
    public void A_failed_read_leaves_the_scope_settable()
    {
        var holder = new DataScopeHolder();
        Assert.Throws<InvalidOperationException>(() => holder.Current);

        holder.Set(DataScope.Shop(1));

        Assert.Equal(DataScope.Shop(1), holder.Current);
        Assert.Throws<InvalidOperationException>(() => holder.Set(DataScope.Shop(2)));
    }

    [Fact]
    public void Setting_the_same_scope_twice_is_allowed()
    {
        var holder = new DataScopeHolder();

        holder.Set(DataScope.Shop(1));
        holder.Set(DataScope.Shop(1));

        Assert.Equal(DataScope.Shop(1), holder.Current);
    }

    [Fact]
    public void Setting_a_different_scope_throws()
    {
        var holder = new DataScopeHolder();
        holder.Set(DataScope.Shop(1));

        Assert.Throws<InvalidOperationException>(() => holder.Set(DataScope.Shop(2)));
        Assert.Throws<InvalidOperationException>(() => holder.Set(DataScope.Platform));
        Assert.Equal(DataScope.Shop(1), holder.Current);
    }

    [Fact]
    public async Task Runner_gives_the_child_its_own_scope_and_leaves_the_parent_unset()
    {
        await using var services = new ServiceCollection()
            .AddDataScope()
            .AddScoped<Lease>()
            .BuildServiceProvider(validateScopes: true);
        await using var request = services.CreateAsyncScope();
        var runner = request.ServiceProvider.GetRequiredService<IDataScopeRunner>();

        Lease? lease = null;
        var inShop = await runner.InShopAsync(
            4,
            child =>
            {
                lease = child.GetRequiredService<Lease>();
                return Task.FromResult(child.GetRequiredService<IDataScope>().Current);
            }
        );
        DataScope? inPlatform = null;
        await runner.InPlatformAsync(child =>
        {
            inPlatform = child.GetRequiredService<IDataScope>().Current;
            return Task.CompletedTask;
        });

        Assert.Equal(DataScope.Shop(4), inShop);
        Assert.Equal(DataScope.Platform, inPlatform);
        Assert.True(lease!.Disposed, "The child scope outlived its work.");

        // Neither set nor read by the children: the pipeline can still set the request's own.
        var own = request.ServiceProvider.GetRequiredService<DataScopeHolder>();
        own.Set(DataScope.Shop(9));
        Assert.Equal(DataScope.Shop(9), own.Current);
    }

    [RequiresDockerFact]
    public async Task Runner_child_context_filters_to_its_shop()
    {
        var shop = await ShopSeed.ShopAsync(fixture);
        var other = await ShopSeed.ShopAsync(fixture);
        try
        {
            await ShopSeed.ProductsAsync(fixture, shop, 2);
            await ShopSeed.ProductsAsync(fixture, other, 3);
            await using var services = FixtureServices.Create(fixture);

            var count = await services
                .GetRequiredService<IDataScopeRunner>()
                .InShopAsync(shop, child => child.GetRequiredService<IApplicationDbContext>().Products.CountAsync());

            Assert.Equal(2, count);
        }
        finally
        {
            await ShopSeed.ClearShelvesAsync(fixture, shop, other);
        }
    }

    /// <summary>
    /// A shop that only ever writes — a TV paired, an order sync's first run — still owns its rows: the stamp
    /// comes from the scope the work runs in, not from whoever is signed in.
    /// </summary>
    [RequiresDockerFact]
    public async Task A_write_in_a_shop_scope_is_stamped_with_that_shop()
    {
        var shop = await ShopSeed.ShopAsync(fixture);
        // The session names another shop. The row must take the scope's.
        await using var services = FixtureServices.Create(
            fixture,
            more => more.AddScoped<ICurrentUser>(_ => FakeCurrentUser.OnTenant(1))
        );

        try
        {
            var storeId = await services
                .GetRequiredService<IDataScopeRunner>()
                .InShopAsync(
                    shop,
                    async child =>
                    {
                        var db = child.GetRequiredService<IApplicationDbContext>();
                        var store = new Store { Name = "Stamped" };
                        db.Stores.Add(store);
                        await db.SaveChangesAsync();
                        return store.Id;
                    }
                );

            await using var read = fixture.CreateContext();
            Assert.Equal(
                shop,
                await read.Stores.IgnoreQueryFilters().Where(s => s.Id == storeId).Select(s => s.TenantId).SingleAsync()
            );
        }
        finally
        {
            await ShopSeed.ClearShelvesAsync(fixture, shop);
        }
    }

    /// <summary>A scoped service that says whether its scope has ended.</summary>
    private sealed class Lease : IDisposable
    {
        public bool Disposed { get; private set; }

        public void Dispose() => Disposed = true;
    }
}
