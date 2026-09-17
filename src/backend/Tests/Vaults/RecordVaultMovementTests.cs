using KuyumSmart.Application.Sales.Common;
using KuyumSmart.Application.Vaults.Common;
using KuyumSmart.Application.Vaults.GetVaultTransactions;
using KuyumSmart.Application.Vaults.RecordMovement;
using KuyumSmart.Domain.Stores;
using KuyumSmart.Domain.Tenants;
using KuyumSmart.Domain.Valuables;
using KuyumSmart.Domain.Vaults;
using KuyumSmart.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;

namespace KuyumSmart.Tests.Vaults;

/// <summary>
/// A movement typed in by hand answers with the transaction the drawer's history lists it as.
/// </summary>
/// <remarks>
/// Against a real server, through the real handler, and read back through the history's own query:
/// the id handed back is only right if it is the row the jeweler will see, numbered <c>M{id}</c>.
/// </remarks>
[Collection(SqlServerCollection.Name)]
public class RecordVaultMovementTests(SqlServerFixture fixture)
{
    private const int Tenant = 1;

    private static readonly DateTimeOffset Morning = new(2026, 9, 17, 9, 0, 0, TimeSpan.Zero);

    [RequiresDockerFact]
    public async Task RecordingAMovement_ReturnsTheTransactionTheHistoryShows()
    {
        var vaultId = await SeedAsync();

        try
        {
            var user = new FakeCurrentUser();
            int recorded;

            await using (var db = fixture.CreateContext(user))
            {
                var result = await new RecordVaultMovementCommandHandler(
                    db,
                    user,
                    StubGoldCoinCatalog.Empty,
                    new VaultPosting(db),
                    new FixedTimeProvider(Morning)
                ).Handle(
                    new RecordVaultMovementCommand(
                        vaultId,
                        ValuableKind.Cash,
                        SettlementUnit.TRY,
                        Purity: null,
                        GoldCoinId: null,
                        Quantity: 1_000m,
                        VaultMovementType.OpeningBalance,
                        OccurredAt: null,
                        Description: "Açılış"
                    ),
                    CancellationToken.None
                );

                Assert.True(result.IsSuccess);
                recorded = result.Value;
            }

            await using (var db = fixture.CreateContext(user))
            {
                var history = await new GetVaultTransactionsQueryHandler(db, user).Handle(
                    new GetVaultTransactionsQuery { VaultId = vaultId },
                    CancellationToken.None
                );

                var row = Assert.Single(history.Value.Items);
                Assert.Equal(recorded, row.Id);
                Assert.Equal($"M{recorded}", row.Number);

                // The id is the transaction's, not the movement's.
                var movement = await db.VaultMovements.SingleAsync(m => m.VaultId == vaultId);
                Assert.Equal(recorded, movement.VaultTransactionId);
                var leg = Assert.Single(row.Legs);
                Assert.Equal(($"movement:{movement.Id}", LegDirection.In, 1_000m), (leg.Id, leg.Direction, leg.Quantity));
            }
        }
        finally
        {
            await ClearAsync();
        }
    }

    private async Task<int> SeedAsync()
    {
        await ClearAsync();

        await using var db = fixture.CreateContext();

        await db.VaultBalances.ExecuteDeleteAsync();
        await db.SaleDocuments.ExecuteDeleteAsync();
        await db.Products.ExecuteDeleteAsync();
        await db.Vaults.ExecuteDeleteAsync();
        await db.Stores.ExecuteDeleteAsync();

        if (!await db.Tenants.AnyAsync())
        {
            db.Tenants.Add(new Tenant { Name = "Goldman" });
            await db.SaveChangesAsync();
        }

        var store = new Store { TenantId = Tenant, Name = "Avcılar" };
        db.Stores.Add(store);
        await db.SaveChangesAsync();

        var kasa = Vault.OpenDrawer("Kasa", store.Id);
        kasa.TenantId = Tenant;
        db.Vaults.Add(kasa);
        await db.SaveChangesAsync();

        // Transaction ids well ahead of movement ids, so the two can never be mistaken for each other.
        await db.Database.ExecuteSqlRawAsync(
            """
            DECLARE @reseed nvarchar(200) = N'DBCC CHECKIDENT (''VaultTransactions'', RESEED, '
                + CAST(CAST(IDENT_CURRENT('VaultMovements') AS bigint) + 1000 AS nvarchar(20)) + N') WITH NO_INFOMSGS';
            EXEC (@reseed);
            """
        );

        return kasa.Id;
    }

    /// <summary>A drawer with history cannot be deleted — before the test and after it.</summary>
    private async Task ClearAsync()
    {
        await using var db = fixture.CreateContext();

        await db.VaultMovements.ExecuteDeleteAsync();
        await db.VaultTransactions.ExecuteDeleteAsync();
    }
}
