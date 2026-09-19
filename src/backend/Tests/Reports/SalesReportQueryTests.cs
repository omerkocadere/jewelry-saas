using KuyumSmart.Application.Reports.Common;
using KuyumSmart.Application.Reports.GetSalesReport;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.ExchangeRates;
using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Sales;
using KuyumSmart.Domain.Stores;
using KuyumSmart.Domain.Tenants;
using KuyumSmart.Domain.Valuables;
using KuyumSmart.Domain.Vaults;
using KuyumSmart.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;

namespace KuyumSmart.Tests.Reports;

/// <summary>
/// The sales report counts a sold piece at the has its fiş sealed, and says so about the ones nothing
/// sealed.
/// </summary>
/// <remarks>
/// <para><b>Against a real server, because the whole figure is a grouped left join.</b> The report reads
/// <c>SaleDocumentItem.FineValue</c> through <c>SoldFineValue.PerProduct</c> — a subquery that has to
/// keep a sale with no seal, drop a cancelled document's leg, and never double a sale by matching twice.
/// None of that is visible client-side, and <c>SalesProjectionTests</c> only reads the SQL rather than
/// running it.</para>
///
/// <para><b>The fixture is built so that reading the card instead would fail.</b> The ring's card now says
/// 2,170 g and its fiş says 1,714: somebody edited the işçilik after the sale, which is exactly what must
/// not restate a closed document. One shop, six sales, and each one is a case — two sealed gold, one
/// sealed silver, one rung up off a fiş, one whose fiş was cancelled and then rung up again, and a watch
/// that carries no has at all.</para>
/// </remarks>
[Collection(SqlServerCollection.Name)]
public class SalesReportQueryTests(SqlServerFixture fixture)
{
    /// <summary><see cref="FakeCurrentUser"/>'s tenant, stamped by hand on every row seeded below.</summary>
    private const int Tenant = 1;

    private static readonly DateTimeOffset Now = new(2026, 9, 19, 9, 0, 0, TimeSpan.Zero);

    /// <summary>The day every sale below was rung up — one calendar day, so the daily series has one row.</summary>
    private static readonly DateTimeOffset SoldOn = new(2026, 9, 15, 10, 0, 0, TimeSpan.Zero);

    /// <summary>What the ring's fiş sealed: 2,00 g of 14K at the 272 milyem it carried that day.</summary>
    private const decimal RingSealed = 1.714m;

    /// <summary>What the ring's card says now, after somebody raised its işçilik to 500 milyem.</summary>
    private const decimal RingCardToday = 2.170m;

    /// <summary>Ten grams of 22K at 150 milyem: <c>(0,150 + 0,916) × 10,00 = 10,660</c>.</summary>
    private const decimal BraceletSealed = 10.660m;

    /// <summary>Forty grams of 925 at 120 milyem: <c>(0,120 + 0,925) × 40,00 = 41,800</c> has gümüş.</summary>
    private const decimal ChainSealed = 41.800m;

    private sealed record Sold(SalesReportDto Report, IReadOnlyList<Product> Pieces);

    private static Product Card(
        int storeId,
        int categoryId,
        string code,
        MetalType? metal,
        Karat? purity,
        decimal? netWeight,
        decimal? workmanship,
        PricingMode mode = PricingMode.GramBased,
        FixedCostInfo? fixedCost = null
    ) =>
        new()
        {
            TenantId = Tenant,
            StoreId = storeId,
            CategoryId = categoryId,
            Code = code,
            Created = Now.AddDays(-30),
            PricingMode = mode,
            MetalType = metal,
            Purity = purity,
            GrossWeight = netWeight,
            NetWeight = netWeight,
            Workmanship = workmanship,
            FixedCostInfo = fixedCost,
        };

    private static SaleDocument Fis(
        int storeId,
        int vaultId,
        string no,
        SaleKind kind,
        IReadOnlyCollection<SaleDocumentItem> items
    )
    {
        var fis = SaleDocument.Complete(
            no,
            storeId,
            vaultId,
            customerId: null,
            DisplayCurrency.TRY,
            kind,
            items,
            // Settled in cash to the lira, so the document needs no customer. What it was paid with is
            // beside the point here: the report reads the item legs, never the tenders.
            [FisLines.Taken(items.Sum(i => i.LineTotal))],
            LedgerResidual.InMoney(SettlementUnit.TRY, 0m),
            new SaleSeal(7_000m, PureGoldRateSource.Feed, kind == SaleKind.Silver ? 60m : null, 0m),
            new SaleDocumentContext(SoldOn, null, "Ayşe")
        );

        fis.TenantId = Tenant;
        return fis;
    }

    private async Task<Sold> ReadAsync()
    {
        List<Product> pieces;

        await using (var db = fixture.CreateContext())
        {
            // Each test owns the tables it reads — parent-last, because a sold product is referenced by
            // the fiş line that sold it and a drawer by its branch.
            await db.SaleDocuments.ExecuteDeleteAsync();
            await db.Products.ExecuteDeleteAsync();
            await db.VaultBalances.ExecuteDeleteAsync();
            await db.VaultMovements.ExecuteDeleteAsync();
            await db.VaultTransactions.ExecuteDeleteAsync();
            await db.Vaults.ExecuteDeleteAsync();
            await db.Categories.ExecuteDeleteAsync();
            await db.Stores.ExecuteDeleteAsync();

            if (!await db.Tenants.AnyAsync())
            {
                db.Tenants.Add(new Tenant { Name = "Goldman" });
                await db.SaveChangesAsync();
            }

            var store = new Store { TenantId = Tenant, Name = "Avcılar" };
            var rings = new Category { Code = "YUZ", Name = "Yüzük" };
            var watches = new Category { Code = "SAT", Name = "Saat" };
            db.Stores.Add(store);
            db.Categories.AddRange(rings, watches);
            await db.SaveChangesAsync();

            var vault = Vault.OpenDrawer("Kasa", store.Id);
            vault.TenantId = Tenant;
            db.Vaults.Add(vault);
            await db.SaveChangesAsync();

            // The card was edited after the sale: 500 milyem of işçilik where the fiş was sealed at 272.
            var ring = Card(store.Id, rings.Id, "YUZ-0001", MetalType.Gold, Karat.Karat14, 2.00m, 0.500m);
            var bracelet = Card(store.Id, rings.Id, "YUZ-0002", MetalType.Gold, Karat.Karat22, 10.00m, 0.150m);
            var chain = Card(store.Id, rings.Id, "YUZ-0003", MetalType.Silver, Karat.Silver925, 40.00m, 0.120m);
            // Rung up at the product screen, which writes no document and so seals no has.
            var offFis = Card(store.Id, rings.Id, "YUZ-0004", MetalType.Gold, Karat.Karat14, 3.00m, 0.272m);
            // Sold on a fiş, that fiş cancelled, then rung up again at the product screen. Its leg
            // survives the cancellation and must not be read as this sale's has.
            var reversed = Card(store.Id, rings.Id, "YUZ-0005", MetalType.Gold, Karat.Karat14, 2.00m, 0.272m);
            var watch = Card(
                store.Id,
                watches.Id,
                "SAT-0001",
                null,
                null,
                null,
                null,
                mode: PricingMode.FixedCost,
                fixedCost: new FixedCostInfo(100m, DisplayCurrency.EUR)
            );

            pieces = [ring, bracelet, chain, offFis, reversed, watch];
            db.Products.AddRange(pieces);
            await db.SaveChangesAsync();

            foreach (var piece in pieces)
                piece.MarkSold(12_000m, DisplayCurrency.TRY, SoldOn, null, "Ayşe");

            var cancelled = Fis(
                store.Id,
                vault.Id,
                "2026-00003",
                SaleKind.Gold,
                [SaleDocumentItem.ForProduct(reversed, 11_000m, 1.170m, new LegValuation(RingSealed))]
            );
            cancelled.Cancel(SoldOn, null, "Ayşe");

            db.SaleDocuments.AddRange(
                Fis(
                    store.Id,
                    vault.Id,
                    "2026-00001",
                    SaleKind.Gold,
                    [
                        SaleDocumentItem.ForProduct(ring, 12_000m, 1.170m, new LegValuation(RingSealed)),
                        SaleDocumentItem.ForProduct(bracelet, 80_000m, 9.160m, new LegValuation(BraceletSealed)),
                    ]
                ),
                Fis(
                    store.Id,
                    vault.Id,
                    "2026-00002",
                    SaleKind.Silver,
                    [SaleDocumentItem.ForProduct(chain, 3_000m, 0m, new LegValuation(ChainSealed))]
                ),
                cancelled
            );

            await db.SaveChangesAsync();
        }

        await using var context = fixture.CreateContext();

        var handler = new GetSalesReportQueryHandler(context, new FixedTimeProvider(Now));
        var result = await handler.Handle(new GetSalesReportQuery(), CancellationToken.None);

        return new Sold(result.Value, pieces);
    }

    [RequiresDockerFact]
    public async Task TheHeadline_IsWhatTheFislerSealed_NotWhatTheCardsSayToday()
    {
        var (report, pieces) = await ReadAsync();

        Assert.Equal(RingSealed + BraceletSealed, report.TotalFineValueGoldGrams);

        // The assertion that would fail if the report recomputed from the product card: the ring's own
        // card now answers 2,170, and the report has to be deaf to it.
        var ringToday = ProductCost.PureGoldOf(pieces[0]);
        Assert.Equal(RingCardToday, ringToday);
        Assert.NotEqual(ringToday + BraceletSealed, report.TotalFineValueGoldGrams);
    }

    [RequiresDockerFact]
    public async Task SilverIsHasGumus_AndNeverJoinsTheGold()
    {
        var (report, _) = await ReadAsync();

        Assert.Equal(ChainSealed, report.TotalFineValueSilverGrams);
        Assert.Equal(RingSealed + BraceletSealed, report.TotalFineValueGoldGrams);
    }

    [RequiresDockerFact]
    public async Task ASaleNothingSealed_IsCountedRatherThanValuedAtNought()
    {
        var (report, _) = await ReadAsync();

        // Six pieces left the shop. Two of them have no has: the one rung up at the product screen, and
        // the one whose only leg belongs to a cancelled document.
        Assert.Equal(6, report.TotalSaleCount);
        Assert.Equal(2, report.UnvaluedSaleCount);

        // Neither contributes a gram — and the cancelled leg's 1,714 in particular is nowhere in the
        // total, which would otherwise read 14,088.
        Assert.Equal(RingSealed + BraceletSealed, report.TotalFineValueGoldGrams);
    }

    [RequiresDockerFact]
    public async Task AWatchIsNotAGap_BecauseItCarriesNoHasByItsNature()
    {
        var (report, _) = await ReadAsync();

        // The watch is one of the six sales and is not one of the two unvalued ones: a fixed-cost piece
        // earns money, and reporting it as a card somebody has to go and fix would be a false alarm on
        // every watch the shop ever sells.
        Assert.Equal(2, report.UnvaluedSaleCount);

        // It does land in the no-purity bucket, so the purity rows still sum to every sale.
        Assert.Equal(report.TotalSaleCount, report.ByPurity.Sum(p => p.TotalSaleCount));
        Assert.Contains(report.ByPurity, p => p.Id is null && p.TotalSaleCount == 1);
    }

    [RequiresDockerFact]
    public async Task EveryBreakdownAddsBackUpToTheHeadline()
    {
        var (report, _) = await ReadAsync();

        Assert.Equal(report.TotalFineValueGoldGrams, report.ByPurity.Sum(p => p.TotalFineValueGoldGrams));
        Assert.Equal(report.TotalFineValueSilverGrams, report.ByPurity.Sum(p => p.TotalFineValueSilverGrams));
        Assert.Equal(report.TotalFineValueGoldGrams, report.ByCategory.Sum(c => c.TotalFineValueGoldGrams));
        Assert.Equal(report.TotalFineValueGoldGrams, report.ByStore.Sum(s => s.TotalFineValueGoldGrams));
        Assert.Equal(report.TotalFineValueGoldGrams, report.BySeller.Sum(s => s.TotalFineValueGoldGrams));

        // 14K holds the ring plus the two nothing sealed a has for, so its count is three and its has is
        // the ring's alone.
        var karat14 = Assert.Single(report.ByPurity, p => p.Id == (int)Karat.Karat14);
        Assert.Equal(3, karat14.TotalSaleCount);
        Assert.Equal(RingSealed, karat14.TotalFineValueGoldGrams);
    }

    [RequiresDockerFact]
    public async Task TheDailyGrain_TheRecordsAndThePulseRowsReadTheSameSeal()
    {
        var (report, _) = await ReadAsync();

        var day = Assert.Single(report.Daily);
        Assert.Equal(DateOnly.FromDateTime(SoldOn.UtcDateTime), day.Date);
        Assert.Equal(RingSealed + BraceletSealed, day.FineValueGoldGrams);
        Assert.Equal(ChainSealed, day.FineValueSilverGrams);

        // All-time bests are folded out of that same series, so they cannot disagree with it.
        Assert.Equal(RingSealed + BraceletSealed, report.Records.ByGold.Day?.FineValueGoldGrams);
        Assert.Equal(ChainSealed, report.Records.BySilver.Day?.FineValueSilverGrams);

        // The hour-of-day rhythm and the seller × category grid are separate groupings over the same
        // projection — one sale rung up outside the pulse windows would show here as a hole.
        Assert.Equal(RingSealed + BraceletSealed, report.Hourly.Sum(h => h.FineValueGoldGrams));
        Assert.Equal(RingSealed + BraceletSealed, report.Leaders.Sum(l => l.Month.FineValueGoldGrams));
    }

    [RequiresDockerFact]
    public async Task AMonthWithNothingSold_ReadsNoughtRatherThanAGap()
    {
        var (report, _) = await ReadAsync();

        // SUM over no valued row is NULL in SQL, and the twenty-four month grid is added up rather than
        // reported — so every bucket the shop did not trade in has to arrive as a figure, not a hole.
        Assert.Equal(SalesWindow.MonthCount, report.Monthly.Count);

        var sold = Assert.Single(report.Monthly, m => m.SaleCount > 0);
        Assert.Equal(RingSealed + BraceletSealed, sold.FineValueGoldGrams);
        Assert.Equal(ChainSealed, sold.FineValueSilverGrams);

        Assert.All(
            report.Monthly.Where(m => m.SaleCount == 0),
            m =>
            {
                Assert.Equal(0m, m.FineValueGoldGrams);
                Assert.Equal(0m, m.FineValueSilverGrams);
            }
        );
    }
}
