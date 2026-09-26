using KuyumSmart.Application.Valuables.Common;
using KuyumSmart.Application.Common.Interfaces;
using KuyumSmart.Application.Common.Interfaces.Authentication;
using KuyumSmart.Application.Sales.Common;
using KuyumSmart.Application.Vaults.Common;
using KuyumSmart.Application.Vaults.GetVaultTransactions;
using KuyumSmart.Application.Vaults.RecordMovement;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.Products;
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
                var result = await RecordAsync(
                    db,
                    user,
                    vaultId,
                    VaultMovementType.OpeningBalance,
                    Cash(SettlementUnit.TRY, 1_000m)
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

    [RequiresDockerFact]
    public async Task AnEntryOfSeveralValuables_IsOneTransactionWithALinePerValuable()
    {
        var vaultId = await SeedAsync();

        try
        {
            var user = new FakeCurrentUser();

            // A drawer's opening float, typed as the jeweler says it: lira, dollars and 22-karat scrap
            // in one entry.
            await using (var db = fixture.CreateContext(user))
            {
                var result = await RecordAsync(
                    db,
                    user,
                    vaultId,
                    VaultMovementType.OpeningBalance,
                    Cash(SettlementUnit.TRY, 1_000m),
                    Cash(SettlementUnit.USD, 100m),
                    new ValuableLineInput(ValuableKind.ScrapGold, null, Karat.Karat22, null, 12.50m)
                );

                Assert.True(result.IsSuccess);
            }

            await using (var db = fixture.CreateContext(user))
            {
                var history = await new GetVaultTransactionsQueryHandler(db, user).Handle(
                    new GetVaultTransactionsQuery { VaultId = vaultId },
                    CancellationToken.None
                );

                var row = Assert.Single(history.Value.Items);
                Assert.Equal(3, row.Legs.Count);
                Assert.All(row.Legs, leg => Assert.Equal(LegDirection.In, leg.Direction));

                // Every movement under the one header, and every balance moved.
                Assert.Equal(3, await db.VaultMovements.CountAsync(m => m.VaultTransactionId == row.Id));
                Assert.Equal(3, await db.VaultBalances.CountAsync(b => b.VaultId == vaultId));
            }
        }
        finally
        {
            await ClearAsync();
        }
    }

    [RequiresDockerFact]
    public async Task ALineTheDrawerCannotCover_RefusesTheWholeEntry()
    {
        var vaultId = await SeedAsync();

        try
        {
            var user = new FakeCurrentUser();

            await using (var db = fixture.CreateContext(user))
            {
                var opened = await RecordAsync(
                    db,
                    user,
                    vaultId,
                    VaultMovementType.OpeningBalance,
                    Cash(SettlementUnit.TRY, 1_000m)
                );
                Assert.True(opened.IsSuccess);
            }

            // ₺500 the drawer has, and €10 it has never held. Landing the lira alone would leave the
            // jeweler working out which half of what they typed is now on the books.
            await using (var db = fixture.CreateContext(user))
            {
                var result = await RecordAsync(
                    db,
                    user,
                    vaultId,
                    VaultMovementType.Withdrawal,
                    Cash(SettlementUnit.TRY, 500m),
                    Cash(SettlementUnit.EUR, 10m)
                );

                Assert.Equal(VaultErrors.InsufficientQuantity, result.Error);
            }

            await using (var db = fixture.CreateContext(user))
            {
                Assert.Equal(1, await db.VaultTransactions.CountAsync(t => t.VaultId == vaultId));
                Assert.Equal(1_000m, await db.VaultBalances.Where(b => b.VaultId == vaultId).SumAsync(b => b.Quantity));
            }
        }
        finally
        {
            await ClearAsync();
        }
    }

    [RequiresDockerFact]
    public async Task ABankAccount_TakesAnEntryByHand_InItsOwnMoneyOnly()
    {
        // The money already at Garanti on the day the shop starts — no fiş, no transfer and no
        // collection brought it there, so it can only be typed in. In lira it lands; the same entry in
        // dollars is refused, since an account holds only its own money.
        var vaultId = await SeedAsync();
        int accountId;

        await using (var db = fixture.CreateContext())
        {
            var garanti = Vault.OpenBankAccount("Garanti TL", SettlementUnit.TRY);
            garanti.TenantId = Tenant;
            db.Vaults.Add(garanti);
            await db.SaveChangesAsync();
            accountId = garanti.Id;
        }

        try
        {
            var user = new FakeCurrentUser();

            await using (var db = fixture.CreateContext(user))
            {
                var lira = await RecordAsync(
                    db,
                    user,
                    accountId,
                    VaultMovementType.OpeningBalance,
                    Cash(SettlementUnit.TRY, 250_000m)
                );
                Assert.True(lira.IsSuccess);
            }

            await using (var db = fixture.CreateContext(user))
            {
                var dollars = await RecordAsync(
                    db,
                    user,
                    accountId,
                    VaultMovementType.Deposit,
                    Cash(SettlementUnit.USD, 100m)
                );
                Assert.Equal(VaultErrors.BankHoldsOnlyItsOwnMoney, dollars.Error);
            }

            await using (var db = fixture.CreateContext(user))
            {
                var held = await db.VaultBalances.Where(b => b.VaultId == accountId).ToListAsync();
                Assert.Equal((SettlementUnit.TRY, 250_000m), (Assert.Single(held).Currency!.Value, held[0].Quantity));
                Assert.Equal(0, await db.VaultBalances.CountAsync(b => b.VaultId == vaultId));
            }
        }
        finally
        {
            await ClearAsync();
        }
    }

    private static ValuableLineInput Cash(SettlementUnit currency, decimal quantity) =>
        new(ValuableKind.Cash, currency, Purity: null, GoldCoinId: null, quantity);

    private static Task<Result<int>> RecordAsync(
        IApplicationDbContext db,
        ICurrentUser user,
        int vaultId,
        VaultMovementType type,
        params ValuableLineInput[] lines
    ) =>
        new RecordVaultMovementCommandHandler(
            db,
            user,
            StubGoldCoinCatalog.Empty,
            new VaultPosting(db),
            new FixedTimeProvider(Morning)
        ).Handle(
            new RecordVaultMovementCommand(vaultId, type, lines, OccurredAt: null, Description: "Açılış"),
            CancellationToken.None
        );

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
