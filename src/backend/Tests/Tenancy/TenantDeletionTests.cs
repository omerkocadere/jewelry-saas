using KuyumSmart.Application.Common.Extensions;
using KuyumSmart.Application.Common.Tenancy;
using KuyumSmart.Application.Stores.DeleteStore;
using KuyumSmart.Application.Tenants.Delete;
using KuyumSmart.Application.Tenants.Update;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.Stores;
using KuyumSmart.Domain.Tenants;
using KuyumSmart.Tests.Invoicing;
using KuyumSmart.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;

namespace KuyumSmart.Tests.Tenancy;

/// <summary>
/// Deleting a tenant is the platform's act, and reaches every row of that tenant's and none of another's; deleting a
/// store is the tenant's own, and counts the pieces it ever held.
/// </summary>
/// <remarks>
/// The tenant filter answers a platform scope with no tenant's rows, so a cascade that forgot to say it reads across
/// tenants finds nothing to delete, and the tenant's deletion test goes red.
/// </remarks>
[Collection(SqlServerCollection.Name)]
public class TenantDeletionTests(SqlServerFixture fixture) : IAsyncLifetime
{
    /// <summary>The tenants this test stocked: their shelves are cleared after it, the container being
    /// shared.</summary>
    private readonly List<int> _stocked = [];

    public Task InitializeAsync() => Task.CompletedTask;

    public Task DisposeAsync() => TenantSeed.ClearShelvesAsync(fixture, [.. _stocked]);

    [RequiresDockerFact]
    public async Task Deleting_a_tenant_takes_its_own_rows_and_no_one_elses()
    {
        var tenant = await StockedTenantAsync();
        var other = await StockedTenantAsync();

        await using (var platform = fixture.CreateContext(FakeCurrentUser.SuperAdmin()))
            Assert.True(
                (
                    await new DeleteTenantCommandHandler(platform).Handle(
                        new DeleteTenantCommand(tenant),
                        CancellationToken.None
                    )
                ).IsSuccess
            );

        Assert.Equal((true, true, true, false), await StateOfAsync(tenant));
        Assert.Equal((false, false, false, true), await StateOfAsync(other));
    }

    [RequiresDockerFact]
    public async Task A_deleted_tenant_is_not_found_to_change_or_delete_again()
    {
        var tenant = await TenantSeed.TenantAsync(fixture);
        await using var platform = fixture.CreateContext(FakeCurrentUser.SuperAdmin());
        Assert.True(
            (await new DeleteTenantCommandHandler(platform).Handle(new DeleteTenantCommand(tenant), default)).IsSuccess
        );

        var again = await new DeleteTenantCommandHandler(platform).Handle(new DeleteTenantCommand(tenant), default);
        var changed = await new UpdateTenantCommandHandler(platform).Handle(
            new UpdateTenantCommand(tenant, "Yeni ad", null, null, null),
            default
        );

        Assert.Equal(TenantErrors.NotFound, again.Error);
        Assert.Equal(TenantErrors.NotFound, changed.Error);
    }

    /// <summary>A piece the tenant deleted still points at its store, so the store is not deleted under it.</summary>
    [RequiresDockerFact]
    public async Task A_store_whose_pieces_are_all_deleted_is_still_refused()
    {
        var tenant = await TenantSeed.TenantAsync(fixture);
        _stocked.Add(tenant);
        var piece = (await TenantSeed.ProductsAsync(fixture, tenant, 1))[0];
        int store;
        await using (var db = fixture.CreateContext(DataScope.Tenant(tenant)))
        {
            var product = await db.Products.SingleAsync(p => p.Id == piece);
            store = product.StoreId;
            product.IsDeleted = true;
            await db.SaveChangesAsync();
        }

        var admin = FakeCurrentUser.OnTenant(tenant);
        await using var context = fixture.CreateContext(admin);
        var result = await new DeleteStoreCommandHandler(context, admin).Handle(
            new DeleteStoreCommand(store),
            CancellationToken.None
        );

        Assert.Equal(StoreErrors.HasProducts, result.Error);
    }

    /// <summary>A tenant of its own with an owner, a store holding a piece, and its invoicing settings.</summary>
    private async Task<int> StockedTenantAsync()
    {
        var tenant = await TenantSeed.TenantAsync(fixture);
        _stocked.Add(tenant);
        await TenantSeed.UserAsync(fixture, tenant, Roles.TenantAdmin);
        await TenantSeed.ProductsAsync(fixture, tenant, 1);
        await using var db = fixture.CreateContext(DataScope.Tenant(tenant));
        db.InvoicingSettings.Add(InvoicingTestData.Settings());
        await db.SaveChangesAsync();
        return tenant;
    }

    /// <summary>Whether the tenant's owner, store and piece are deleted, and whether its invoicing settings are
    /// left.</summary>
    private async Task<(bool Owner, bool Store, bool Piece, bool Settings)> StateOfAsync(int tenant)
    {
        await using var read = fixture.CreateContext(DataScope.Tenant(tenant));
        return (
            await read.Users.WithDeleted().Where(u => u.TenantId == tenant).Select(u => u.IsDeleted).SingleAsync(),
            await read.Stores.WithDeleted().Select(s => s.IsDeleted).SingleAsync(),
            await read.Products.WithDeleted().Select(p => p.IsDeleted).SingleAsync(),
            await read.InvoicingSettings.AnyAsync()
        );
    }
}
