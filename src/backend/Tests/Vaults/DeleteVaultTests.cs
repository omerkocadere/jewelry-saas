using KuyumSmart.Application.Common.Interfaces.Authentication;
using KuyumSmart.Application.Vaults.Common;
using KuyumSmart.Application.Vaults.DeleteVault;
using KuyumSmart.Application.Vaults.GetVaults;
using KuyumSmart.Application.Vaults.RecordMovement;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.Valuables;
using KuyumSmart.Domain.Vaults;
using KuyumSmart.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;
using static KuyumSmart.Tests.TestSupport.EmptyDrawer;

namespace KuyumSmart.Tests.Vaults;

/// <summary>
/// A drawer nothing has ever touched can be deleted; one with a history can only be closed, and a
/// store's own kasa is never either.
/// </summary>
/// <remarks>
/// <para><b>Against a real server</b>, because the claim is about rows in other tables: "no history"
/// is a set of <c>EXISTS</c> over every table that names a drawer, and the one writer for it is a query
/// the delete and the admin list both ask.</para>
///
/// <para>One shop, one store: an empty drawer "Kasa", a drawer "Vitrin" with a deposit in it, the
/// store's own kasa, and a bank account.</para>
/// </remarks>
[Collection(SqlServerCollection.Name)]
public class DeleteVaultTests(SqlServerFixture fixture)
{
    private static readonly DateTimeOffset Morning = new(2026, 9, 22, 9, 0, 0, TimeSpan.Zero);

    private sealed record Shop(int StoreId, int EmptyId, int UsedId, int StoreKasaId, int BankId);

    /// <summary>
    /// What the shared helper does not clear — before each test and after it. A transfer holds both its
    /// drawers in place, and a drawer this class deleted is soft-deleted: the row stays, invisible to
    /// the neighbours' <c>Vaults.ExecuteDeleteAsync()</c>, and holds its store in place for the next
    /// test that deletes stores.
    /// </summary>
    private async Task CleanUpAsync()
    {
        await using (var db = fixture.CreateContext())
        {
            await db.VaultTransferItems.ExecuteDeleteAsync();
            await db.VaultTransfers.ExecuteDeleteAsync();
            await db.Vaults.IgnoreQueryFilters().Where(v => v.IsDeleted).ExecuteDeleteAsync();
        }

        await ClearAsync(fixture);
    }

    private async Task<Shop> SeedShopAsync()
    {
        await CleanUpAsync();

        var emptyId = await SeedAsync(fixture);

        await using var db = fixture.CreateContext();

        var store = await db.Stores.SingleAsync();

        var used = Vault.OpenDrawer("Vitrin", store.Id);
        used.TenantId = Tenant;
        var storeKasa = Vault.OpenStoreDefault(store, "Avcılar Kasası");
        storeKasa.TenantId = Tenant;
        var bank = Vault.OpenBankAccount("Garanti TL", SettlementUnit.TRY);
        bank.TenantId = Tenant;
        db.Vaults.AddRange(used, storeKasa, bank);
        await db.SaveChangesAsync();

        var user = new FakeCurrentUser();
        await using var posting = fixture.CreateContext(user);
        var deposit = await new RecordVaultMovementCommandHandler(
            posting,
            user,
            StubGoldCoinCatalog.Empty,
            new VaultPosting(posting),
            new FixedTimeProvider(Morning)
        ).Handle(
            new RecordVaultMovementCommand(
                used.Id,
                VaultMovementType.Deposit,
                [Cash(SettlementUnit.TRY, 1_000m)],
                OccurredAt: Morning,
                Description: "Elle"
            ),
            CancellationToken.None
        );
        Assert.True(deposit.IsSuccess, deposit.IsFailure ? deposit.Error.Code : null);

        return new Shop(store.Id, emptyId, used.Id, storeKasa.Id, bank.Id);
    }

    private async Task<Result> DeleteAsync(ICurrentUser user, int vaultId)
    {
        await using var db = fixture.CreateContext(user);

        return await new DeleteVaultCommandHandler(db).Handle(new DeleteVaultCommand(vaultId), CancellationToken.None);
    }

    private async Task<bool> IsLiveAsync(int vaultId)
    {
        await using var db = fixture.CreateContext();

        return await db.Vaults.AnyAsync(v => v.Id == vaultId);
    }

    [RequiresDockerFact]
    public async Task ADrawerNothingRefersTo_IsDeleted_ItsStaffUnassigned_AndItsNameFree()
    {
        var shop = await SeedShopAsync();

        try
        {
            await using (var db = fixture.CreateContext())
            {
                var seller = await CounterSeller.EnsureAsync(db);
                db.VaultUsers.Add(
                    new VaultUser
                    {
                        VaultId = shop.EmptyId,
                        UserId = seller.UserId!.Value,
                        AssignedAt = Morning,
                    }
                );
                await db.SaveChangesAsync();
            }

            var result = await DeleteAsync(new FakeCurrentUser(), shop.EmptyId);

            Assert.True(result.IsSuccess, result.IsFailure ? result.Error.Code : null);

            await using var read = fixture.CreateContext();

            // Soft-deleted, as every vault is: gone from every list, still there for anything that names it.
            Assert.False(await read.Vaults.AnyAsync(v => v.Id == shop.EmptyId));
            Assert.True(await read.Vaults.IgnoreQueryFilters().AnyAsync(v => v.Id == shop.EmptyId && v.IsDeleted));
            Assert.False(await read.VaultUsers.AnyAsync(u => u.VaultId == shop.EmptyId));

            // The name is the shop's again: one name, one place, among the drawers that exist.
            var again = Vault.OpenDrawer("Kasa", shop.StoreId);
            again.TenantId = Tenant;
            read.Vaults.Add(again);
            await read.SaveChangesAsync();
        }
        finally
        {
            await CleanUpAsync();
        }
    }

    [RequiresDockerFact]
    public async Task ADrawerWithAMovement_IsRefused_AndStays()
    {
        var shop = await SeedShopAsync();

        try
        {
            var result = await DeleteAsync(new FakeCurrentUser(), shop.UsedId);

            Assert.True(result.IsFailure);
            Assert.Equal(VaultErrors.HasHistory.Code, result.Error.Code);
            Assert.True(await IsLiveAsync(shop.UsedId));
        }
        finally
        {
            await CleanUpAsync();
        }
    }

    [RequiresDockerFact]
    public async Task ADrawerOnlyATransferPointsAt_IsRefused()
    {
        // ₺1.000 is on its way to the empty drawer and nobody has taken it yet: no movement has landed
        // there, and deleting it would leave a transfer that can be neither accepted nor sent back.
        var shop = await SeedShopAsync();

        try
        {
            await using (var db = fixture.CreateContext())
            {
                var transfer = VaultTransfer.Start(
                    shop.UsedId,
                    shop.EmptyId,
                    Morning,
                    "Vitrinden",
                    [VaultTransferItem.Create(ValuableRef.Cash(SettlementUnit.TRY), 1_000m)]
                );
                transfer.TenantId = Tenant;
                db.VaultTransfers.Add(transfer);
                await db.SaveChangesAsync();
            }

            var result = await DeleteAsync(new FakeCurrentUser(), shop.EmptyId);

            Assert.True(result.IsFailure);
            Assert.Equal(VaultErrors.HasHistory.Code, result.Error.Code);
            Assert.True(await IsLiveAsync(shop.EmptyId));
        }
        finally
        {
            await CleanUpAsync();
        }
    }

    [RequiresDockerFact]
    public async Task ADrawerOnlyATransferLeftFrom_IsRefused()
    {
        // The other end of the same question: a transfer names the drawer it left as well as the one it
        // is for, and the drawer it left is no freer to go. Asked of each end on its own, so this is
        // the half the test above does not reach.
        var shop = await SeedShopAsync();

        try
        {
            await using (var db = fixture.CreateContext())
            {
                var transfer = VaultTransfer.Start(
                    shop.EmptyId,
                    shop.UsedId,
                    Morning,
                    "Vitrine",
                    [VaultTransferItem.Create(ValuableRef.Cash(SettlementUnit.TRY), 1_000m)]
                );
                transfer.TenantId = Tenant;
                db.VaultTransfers.Add(transfer);
                await db.SaveChangesAsync();
            }

            var result = await DeleteAsync(new FakeCurrentUser(), shop.EmptyId);

            Assert.True(result.IsFailure);
            Assert.Equal(VaultErrors.HasHistory.Code, result.Error.Code);
            Assert.True(await IsLiveAsync(shop.EmptyId));
        }
        finally
        {
            await CleanUpAsync();
        }
    }

    [RequiresDockerFact]
    public async Task AStoresOwnKasa_IsNeverDeleted_EvenWithNothingInIt()
    {
        var shop = await SeedShopAsync();

        try
        {
            var result = await DeleteAsync(new FakeCurrentUser(), shop.StoreKasaId);

            Assert.True(result.IsFailure);
            Assert.Equal(VaultErrors.StoreKasaCannotBeDeleted.Code, result.Error.Code);
            Assert.True(await IsLiveAsync(shop.StoreKasaId));
        }
        finally
        {
            await CleanUpAsync();
        }
    }

    [RequiresDockerFact]
    public async Task ABankAccount_IsNotDeletedByTheDrawerScreen()
    {
        var shop = await SeedShopAsync();

        try
        {
            var result = await DeleteAsync(new FakeCurrentUser(), shop.BankId);

            Assert.True(result.IsFailure);
            Assert.Equal(VaultErrors.NotADrawer.Code, result.Error.Code);
            Assert.True(await IsLiveAsync(shop.BankId));
        }
        finally
        {
            await CleanUpAsync();
        }
    }

    [RequiresDockerFact]
    public async Task AnotherShopsDrawer_IsNotFound_AndStays()
    {
        var shop = await SeedShopAsync();

        try
        {
            var result = await DeleteAsync(FakeCurrentUser.OnTenant(2), shop.EmptyId);

            Assert.True(result.IsFailure);
            Assert.Equal(VaultErrors.NotFound(shop.EmptyId).Code, result.Error.Code);
            Assert.True(await IsLiveAsync(shop.EmptyId));
        }
        finally
        {
            await CleanUpAsync();
        }
    }

    [RequiresDockerFact]
    public async Task TheAdminList_SaysWhichDrawersCanBeDeleted()
    {
        var shop = await SeedShopAsync();

        try
        {
            var user = new FakeCurrentUser();
            await using var db = fixture.CreateContext(user);

            var page = (await new GetVaultsQueryHandler(db).Handle(new GetVaultsQuery(), CancellationToken.None)).Value;

            Assert.True(page.Items.Single(v => v.Id == shop.EmptyId).CanDelete);
            Assert.False(page.Items.Single(v => v.Id == shop.UsedId).CanDelete);
            Assert.False(page.Items.Single(v => v.Id == shop.StoreKasaId).CanDelete);
        }
        finally
        {
            await CleanUpAsync();
        }
    }
}
