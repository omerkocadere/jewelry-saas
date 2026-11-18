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

        holder.SetOnce(DataScope.Tenant(1));

        Assert.Equal(DataScope.Tenant(1), holder.Current);
        Assert.Throws<InvalidOperationException>(() => holder.SetOnce(DataScope.Tenant(2)));
    }

    [Fact]
    public void Setting_the_same_scope_twice_is_allowed()
    {
        var holder = new DataScopeHolder();

        holder.SetOnce(DataScope.Tenant(1));
        holder.SetOnce(DataScope.Tenant(1));

        Assert.Equal(DataScope.Tenant(1), holder.Current);
    }

    [Fact]
    public void Setting_a_different_scope_throws()
    {
        var holder = new DataScopeHolder();
        holder.SetOnce(DataScope.Tenant(1));

        Assert.Throws<InvalidOperationException>(() => holder.SetOnce(DataScope.Tenant(2)));
        Assert.Throws<InvalidOperationException>(() => holder.SetOnce(DataScope.Platform));
        Assert.Equal(DataScope.Tenant(1), holder.Current);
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
        var inTenant = await runner.InTenantAsync(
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

        Assert.Equal(DataScope.Tenant(4), inTenant);
        Assert.Equal(DataScope.Platform, inPlatform);
        Assert.True(lease!.Disposed, "The child scope outlived its work.");

        // Neither set nor read by the children: the pipeline can still set the request's own.
        var own = request.ServiceProvider.GetRequiredService<DataScopeHolder>();
        own.SetOnce(DataScope.Tenant(9));
        Assert.Equal(DataScope.Tenant(9), own.Current);
    }

    [RequiresDockerFact]
    public async Task Runner_child_context_filters_to_its_tenant()
    {
        var tenant = await TenantSeed.TenantAsync(fixture);
        var other = await TenantSeed.TenantAsync(fixture);
        try
        {
            await TenantSeed.ProductsAsync(fixture, tenant, 2);
            await TenantSeed.ProductsAsync(fixture, other, 3);
            await using var services = FixtureServices.Create(fixture);

            var count = await services
                .GetRequiredService<IDataScopeRunner>()
                .InTenantAsync(
                    tenant,
                    child => child.GetRequiredService<IApplicationDbContext>().Products.CountAsync()
                );

            Assert.Equal(2, count);
        }
        finally
        {
            await TenantSeed.ClearShelvesAsync(fixture, tenant, other);
        }
    }

    /// <summary>
    /// A tenant that only ever writes — a TV paired, an order sync's first run — still owns its rows: the stamp
    /// comes from the scope the work runs in, not from whoever is signed in.
    /// </summary>
    [RequiresDockerFact]
    public async Task A_write_in_a_tenant_scope_is_stamped_with_that_tenant()
    {
        var tenant = await TenantSeed.TenantAsync(fixture);
        // The session names another tenant. The row must take the scope's.
        await using var services = FixtureServices.Create(
            fixture,
            more => more.AddScoped<ICurrentUser>(_ => FakeCurrentUser.OnTenant(1))
        );

        try
        {
            var storeId = await services
                .GetRequiredService<IDataScopeRunner>()
                .InTenantAsync(
                    tenant,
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
                tenant,
                await read.Stores.IgnoreQueryFilters().Where(s => s.Id == storeId).Select(s => s.TenantId).SingleAsync()
            );
        }
        finally
        {
            await TenantSeed.ClearShelvesAsync(fixture, tenant);
        }
    }

    /// <summary>A scoped service that says whether its scope has ended.</summary>
    private sealed class Lease : IDisposable
    {
        public bool Disposed { get; private set; }

        public void Dispose() => Disposed = true;
    }
}
