using KuyumSmart.Application.Valuables.Common;
using KuyumSmart.Application.Vaults.Common;
using KuyumSmart.Domain.Stores;
using KuyumSmart.Domain.Tenants;
using KuyumSmart.Domain.Valuables;
using KuyumSmart.Domain.Vaults;
using KuyumSmart.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;

namespace KuyumSmart.Tests.Vaults;

/// <summary>
/// The Kasa card's "last moved" clock: each drawer's latest movement, read for every card at once.
/// </summary>
/// <remarks>
/// <para>Against a real server because the rule is a query shape: one round trip for all the cards, and
/// per drawer a correlated MAX that SQL Server answers with a backward seek on the movements' date index
/// rather than by reading every movement the drawer ever had.</para>
///
/// <para>Kasa: an opening yesterday, and a deposit and an expense this morning — written latest first,
/// so the answer is the latest time and not the latest row. Depo: nothing, ever.</para>
/// </remarks>
[Collection(SqlServerCollection.Name)]
public class VaultCardClockTests(SqlServerFixture fixture)
{
    private const int Tenant = 1;

    private static readonly DateTimeOffset Morning = new(2026, 9, 17, 9, 0, 0, TimeSpan.Zero);

    private static readonly ValuableRef Lira = ValuableRef.Cash(SettlementUnit.TRY);

    [RequiresDockerFact]
    public async Task EachCard_ReadsItsDrawersLatestMovement_AndAnUntouchedDrawerReadsNone()
    {
        var (kasaId, depoId) = await SeedAsync();

        try
        {
            var user = new FakeCurrentUser();
            await using var db = fixture.CreateContext(user);

            var feed = new StubExchangeRateService(gramRate: 7_000m);
            var rates = new FineGramRates(feed);
            var valuer = new Valuer(new TenantRateSheet(db, user, TimeProvider.System), StubGoldCoinCatalog.Empty, rates);

            var vaults = await db.Vaults.AsNoTracking().Where(v => v.Id == kasaId || v.Id == depoId).ToListAsync();

            var cards = await VaultSummaryMapper.MapAsync(vaults, db, valuer, CancellationToken.None);

            Assert.Equal(Morning.AddHours(2), cards.Single(c => c.Id == kasaId).LastMovementAt);
            Assert.Null(cards.Single(c => c.Id == depoId).LastMovementAt);
        }
        finally
        {
            await ClearAsync();
        }
    }

    private async Task<(int KasaId, int DepoId)> SeedAsync()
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
        var depo = Vault.OpenDrawer("Depo", store.Id);
        kasa.TenantId = depo.TenantId = Tenant;
        db.Vaults.AddRange(kasa, depo);
        await db.SaveChangesAsync();

        foreach (var (at, type) in new[]
        {
            (Morning.AddHours(2), VaultMovementType.Deposit),
            (Morning.AddHours(1), VaultMovementType.Expense),
            (Morning.AddDays(-1), VaultMovementType.OpeningBalance),
        })
        {
            var transaction = VaultTransaction.Open(kasa.Id, VaultSourceKind.Manual, sourceId: null, at);
            transaction.TenantId = Tenant;

            var movement = VaultMovement.Create(transaction, Lira, 10m, type, new VaultMovementContext(at, null, "Ayşe"));
            movement.TenantId = Tenant;
            db.VaultMovements.Add(movement);
            await db.SaveChangesAsync();
        }

        return (kasa.Id, depo.Id);
    }

    /// <summary>A drawer with history cannot be deleted — before the test and after it.</summary>
    private async Task ClearAsync()
    {
        await using var db = fixture.CreateContext();

        await db.VaultMovements.ExecuteDeleteAsync();
        await db.VaultTransactions.ExecuteDeleteAsync();
    }
}
