using KuyumSmart.Application.Common.Interfaces.Authentication;
using KuyumSmart.Application.Vaults.Common;
using KuyumSmart.Application.Vaults.GetVaultMovements;
using KuyumSmart.Domain.Stores;
using KuyumSmart.Domain.Tenants;
using KuyumSmart.Domain.Valuables;
using KuyumSmart.Domain.Vaults;
using KuyumSmart.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;

namespace KuyumSmart.Tests.Vaults;

/// <summary>
/// A drawer's history, read by the seller the drawer is assigned to: the ledger line as it was written.
/// </summary>
/// <remarks>
/// <para><b>Against a real server</b>, because the endpoint is open to the counter and the rule that
/// lets this seller read this drawer is a join on <c>VaultUser</c>.</para>
///
/// <para>One row: ₺30.000 paid out. A movement is a quantity and nothing more, so there is no figure on
/// it for any role to withhold.</para>
/// </remarks>
[Collection(SqlServerCollection.Name)]
public class VaultMovementsQueryTests(SqlServerFixture fixture)
{
    private const int Tenant = 1;

    /// <summary>Seeds the drawer and its one row, and returns the drawer and the seller assigned to it.</summary>
    private async Task<(int VaultId, FakeCurrentUser Seller)> SeedAsync()
    {
        await using var db = fixture.CreateContext();

        await db.VaultBalances.ExecuteDeleteAsync();
        await db.VaultMovements.ExecuteDeleteAsync();
        await db.SaleDocuments.ExecuteDeleteAsync();
        await db.Products.ExecuteDeleteAsync();
        await db.Vaults.ExecuteDeleteAsync();
        await db.Stores.ExecuteDeleteAsync();

        if (!await db.Tenants.AnyAsync())
        {
            db.Tenants.Add(new Tenant { Name = "Goldman" });
            await db.SaveChangesAsync();
        }

        var seller = await CounterSeller.EnsureAsync(db);

        var store = new Store { TenantId = Tenant, Name = "Avcılar" };
        db.Stores.Add(store);
        await db.SaveChangesAsync();

        var vault = Vault.OpenDrawer("Kasa", store.Id);
        vault.TenantId = Tenant;
        vault.AssignedUsers.Add(new VaultUser { UserId = seller.UserId!.Value });
        db.Vaults.Add(vault);
        await db.SaveChangesAsync();

        var payout = VaultMovement.Create(
            vault.Id,
            ValuableRef.Cash(SettlementUnit.TRY),
            30_000m,
            VaultMovementType.Withdrawal,
            new VaultMovementContext(new DateTimeOffset(2026, 9, 14, 10, 0, 0, TimeSpan.Zero), null, "Ayşe")
        );
        payout.TenantId = Tenant;

        db.VaultMovements.Add(payout);
        await db.SaveChangesAsync();

        return (vault.Id, seller);
    }

    /// <summary>Reads the drawer's history as <paramref name="reader"/>; it holds the one row.</summary>
    private async Task<VaultMovementDto> OnlyRowAsync(int vaultId, ICurrentUser reader)
    {
        await using var context = fixture.CreateContext(reader);

        var handler = new GetVaultMovementsQueryHandler(context, reader);
        var result = await handler.Handle(new GetVaultMovementsQuery { VaultId = vaultId }, CancellationToken.None);

        Assert.True(result.IsSuccess);
        return Assert.Single(result.Value.Items);
    }

    /// <summary>Clears the history seeded here.</summary>
    /// <remarks>
    /// After the test as well as before it: a drawer with history cannot be deleted, and some
    /// neighbours on this container clear drawers without clearing their history first.
    /// </remarks>
    private async Task ClearAsync()
    {
        await using var db = fixture.CreateContext();

        await db.VaultMovements.ExecuteDeleteAsync();
    }

    [RequiresDockerFact]
    public async Task TheSellerAssignedToTheDrawer_ReadsTheLedgerLine()
    {
        var (vaultId, seller) = await SeedAsync();

        try
        {
            var row = await OnlyRowAsync(vaultId, seller);

            Assert.Equal(-30_000m, row.Quantity);
            Assert.Equal(VaultMovementType.Withdrawal, row.MovementType);
            Assert.Equal("CASH:TRY", row.Asset.AssetKey);
            Assert.Equal("Ayşe", row.ActorFullName);
        }
        finally
        {
            await ClearAsync();
        }
    }
}
