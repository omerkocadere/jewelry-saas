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
/// Deleting a shop is the platform's act, and reaches every row of that shop's and none of another's; deleting a
/// store is the shop's own, and counts the pieces it ever held.
/// </summary>
/// <remarks>
/// Under the tenant filter as it stands a platform scope still reads every shop, so the shop's deletion passes whether
/// or not its cascade says it reads across shops; once the filter answers a platform scope with nothing, a cascade
/// that leans on the old reading finds nothing to delete.
/// </remarks>
[Collection(SqlServerCollection.Name)]
public class ShopDeletionTests(SqlServerFixture fixture) : IAsyncLifetime
{
    /// <summary>The shops this test stocked: their shelves are cleared after it, the container being shared.</summary>
    private readonly List<int> _stocked = [];

    public Task InitializeAsync() => Task.CompletedTask;

    public Task DisposeAsync() => ShopSeed.ClearShelvesAsync(fixture, [.. _stocked]);

    [RequiresDockerFact]
    public async Task Deleting_a_shop_takes_its_own_rows_and_no_one_elses()
    {
        var shop = await StockedShopAsync();
        var other = await StockedShopAsync();

        await using (var platform = fixture.CreateContext(FakeCurrentUser.SuperAdmin()))
            Assert.True(
                (
                    await new DeleteTenantCommandHandler(platform).Handle(
                        new DeleteTenantCommand(shop),
                        CancellationToken.None
                    )
                ).IsSuccess
            );

        Assert.Equal((true, true, true, false), await StateOfAsync(shop));
        Assert.Equal((false, false, false, true), await StateOfAsync(other));
    }

    [RequiresDockerFact]
    public async Task A_deleted_shop_is_not_found_to_change_or_delete_again()
    {
        var shop = await ShopSeed.ShopAsync(fixture);
        await using var platform = fixture.CreateContext(FakeCurrentUser.SuperAdmin());
        Assert.True(
            (await new DeleteTenantCommandHandler(platform).Handle(new DeleteTenantCommand(shop), default)).IsSuccess
        );

        var again = await new DeleteTenantCommandHandler(platform).Handle(new DeleteTenantCommand(shop), default);
        var changed = await new UpdateTenantCommandHandler(platform).Handle(
            new UpdateTenantCommand(shop, "Yeni ad", null, null, null),
            default
        );

        Assert.Equal(TenantErrors.NotFound, again.Error);
        Assert.Equal(TenantErrors.NotFound, changed.Error);
    }

    /// <summary>A piece the shop deleted still points at its store, so the store is not deleted under it.</summary>
    [RequiresDockerFact]
    public async Task A_store_whose_pieces_are_all_deleted_is_still_refused()
    {
        var shop = await ShopSeed.ShopAsync(fixture);
        _stocked.Add(shop);
        var piece = (await ShopSeed.ProductsAsync(fixture, shop, 1))[0];
        int store;
        await using (var db = fixture.CreateContext(DataScope.Shop(shop)))
        {
            var product = await db.Products.SingleAsync(p => p.Id == piece);
            store = product.StoreId;
            product.IsDeleted = true;
            await db.SaveChangesAsync();
        }

        var admin = FakeCurrentUser.OnTenant(shop);
        await using var context = fixture.CreateContext(admin);
        var result = await new DeleteStoreCommandHandler(context, admin).Handle(
            new DeleteStoreCommand(store),
            CancellationToken.None
        );

        Assert.Equal(StoreErrors.HasProducts, result.Error);
    }

    /// <summary>A shop of its own with an owner, a store holding a piece, and its invoicing settings.</summary>
    private async Task<int> StockedShopAsync()
    {
        var shop = await ShopSeed.ShopAsync(fixture);
        _stocked.Add(shop);
        await ShopSeed.UserAsync(fixture, shop, Roles.TenantAdmin);
        await ShopSeed.ProductsAsync(fixture, shop, 1);
        await using var db = fixture.CreateContext(DataScope.Shop(shop));
        db.InvoicingSettings.Add(InvoicingTestData.Settings());
        await db.SaveChangesAsync();
        return shop;
    }

    /// <summary>Whether the shop's owner, store and piece are deleted, and whether its invoicing settings are
    /// left.</summary>
    private async Task<(bool Owner, bool Store, bool Piece, bool Settings)> StateOfAsync(int shop)
    {
        await using var read = fixture.CreateContext(DataScope.Shop(shop));
        return (
            await read.Users.WithDeleted().Where(u => u.TenantId == shop).Select(u => u.IsDeleted).SingleAsync(),
            await read.Stores.WithDeleted().Select(s => s.IsDeleted).SingleAsync(),
            await read.Products.WithDeleted().Select(p => p.IsDeleted).SingleAsync(),
            await read.InvoicingSettings.AnyAsync()
        );
    }
}
