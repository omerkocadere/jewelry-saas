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
/// The sales report counts a sold piece at the has its sale sealed, whichever door it left by, and says
/// so about the ones nothing could value.
/// </summary>
/// <remarks>
/// <para><b>Against a real server, because the figure is a coalesce over a grouped left join.</b> The
/// report reads <c>Product.SoldFineValue</c> first and <c>SaleDocumentItem.FineValue</c> through
/// <c>DocumentSeal.PerProduct</c> second — a subquery that has to keep a sale with no seal, drop a
/// cancelled document's leg, and never double a sale by matching twice or by adding the two seals
/// together. None of that is visible client-side, and <c>SalesProjectionTests</c> only reads the SQL
/// rather than running it.</para>
///
/// <para><b>The fixture is built so that reading the card instead would fail.</b> The ring's card now
/// says 2,170 g and its sale sealed 1,714: somebody edited the işçilik afterwards, which is exactly
/// what must not restate a closed sale. One shop, seven sales, and each one is a case — two sealed on a
/// gold fiş, one on a silver one, one rung up at the product screen with no document behind it at all,
/// one whose fiş was cancelled and was then rung up again at a different işçilik, a watch that carries
/// no has by its nature, and a card nobody finished.</para>
/// </remarks>
[Collection(SqlServerCollection.Name)]
public class SalesReportQueryTests(SqlServerFixture fixture)
{
    /// <summary><see cref="FakeCurrentUser"/>'s tenant, stamped by hand on every row seeded below.</summary>
    private const int Tenant = 1;

    private static readonly DateTimeOffset Now = new(2026, 9, 19, 9, 0, 0, TimeSpan.Zero);

    /// <summary>The day every sale below was rung up — one calendar day, so the daily series has one row.</summary>
    private static readonly DateTimeOffset SoldOn = new(2026, 9, 15, 10, 0, 0, TimeSpan.Zero);

    /// <summary>What the ring's sale sealed: 2,00 g of 14K at the 272 milyem it carried that day.</summary>
    private const decimal RingSealed = 1.714m;

    /// <summary>What the ring's card says now, after somebody raised its işçilik to 500 milyem.</summary>
    private const decimal RingCardToday = 2.170m;

    /// <summary>Ten grams of 22K at 150 milyem: <c>(0,150 + 0,916) × 10,00 = 10,660</c>.</summary>
    private const decimal BraceletSealed = 10.660m;

    /// <summary>Forty grams of 925 at 120 milyem: <c>(0,120 + 0,925) × 40,00 = 41,800</c> has gümüş.</summary>
    private const decimal ChainSealed = 41.800m;

    /// <summary>
    /// Three grams of 14K at 272 milyem: <c>(0,272 + 0,585) × 3,00 = 2,571</c>. Rung up at the product
    /// screen, so this figure exists only on the product row.
    /// </summary>
    private const decimal OffFisSealed = 2.571m;

    /// <summary>
    /// Two grams of 14K at 400 milyem: <c>(0,400 + 0,585) × 2,00 = 1,970</c> — the second sale of the
    /// piece whose first fiş was cancelled, at the işçilik its card carried by then.
    /// </summary>
    private const decimal RerungSealed = 1.970m;

    /// <summary>Every gram of has altın the seven sales sealed.</summary>
    private const decimal GoldSealed = RingSealed + BraceletSealed + OffFisSealed + RerungSealed;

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
            // beside the point here: the report reads the has a sale sealed, never the tenders.
            [FisLines.Taken(items.Sum(i => i.LineTotal))],
            LedgerResidual.InMoney(SettlementUnit.TRY, 0m),
            new SaleSeal(7_000m, PureGoldRateSource.Feed, kind == SaleKind.Silver ? 60m : null, 0m),
            new SaleDocumentContext(SoldOn, null, "Ayşe")
        );

        fis.TenantId = Tenant;
        return fis;
    }

    private static void Sell(Product piece) => piece.MarkSold(12_000m, DisplayCurrency.TRY, SoldOn, null, "Ayşe");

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

            var ring = Card(store.Id, rings.Id, "YUZ-0001", MetalType.Gold, Karat.Karat14, 2.00m, 0.272m);
            var bracelet = Card(store.Id, rings.Id, "YUZ-0002", MetalType.Gold, Karat.Karat22, 10.00m, 0.150m);
            var chain = Card(store.Id, rings.Id, "YUZ-0003", MetalType.Silver, Karat.Silver925, 40.00m, 0.120m);
            // Rung up at the product screen, which writes no document — so the product row is the only
            // place its has can live.
            var offFis = Card(store.Id, rings.Id, "YUZ-0004", MetalType.Gold, Karat.Karat14, 3.00m, 0.272m);
            // Sold on a fiş, that fiş cancelled, then rung up again at the product screen — at a
            // different işçilik, so the cancelled leg's figure and this sale's are two distinct numbers.
            var rerung = Card(store.Id, rings.Id, "YUZ-0005", MetalType.Gold, Karat.Karat14, 2.00m, 0.272m);
            // Nobody typed an işçilik, so neither seal can value it: ProductCost is one call and both
            // doors make it.
            var unfinished = Card(store.Id, rings.Id, "YUZ-0006", MetalType.Gold, Karat.Karat14, 2.00m, null);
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

            pieces = [ring, bracelet, chain, offFis, rerung, unfinished, watch];
            db.Products.AddRange(pieces);
            await db.SaveChangesAsync();

            // ── The first five sales, each sealing the card as it stood ────────────
            foreach (var piece in pieces)
                Sell(piece);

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
                )
            );

            // ── The cancelled fiş, and the second sale of the same piece ───────────
            var cancelled = Fis(
                store.Id,
                vault.Id,
                "2026-00003",
                SaleKind.Gold,
                [SaleDocumentItem.ForProduct(rerung, 11_000m, 1.170m, new LegValuation(RingSealed))]
            );
            cancelled.Cancel(SoldOn, null, "Ayşe");
            db.SaleDocuments.Add(cancelled);

            // Cancelling hands the piece back and takes its seal with it; the leg row survives.
            rerung.ReturnToStock();
            rerung.Workmanship = 0.400m;
            Sell(rerung);

            // ── And the edit that must not restate the ring's closed sale ──────────
            ring.Workmanship = 0.500m;

            await db.SaveChangesAsync();
        }

        await using var context = fixture.CreateContext();

        var handler = new GetSalesReportQueryHandler(context, new FixedTimeProvider(Now));
        var result = await handler.Handle(new GetSalesReportQuery(), CancellationToken.None);

        return new Sold(result.Value, pieces);
    }

    [RequiresDockerFact]
    public async Task TheHeadline_IsWhatTheSalesSealed_NotWhatTheCardsSayToday()
    {
        var (report, pieces) = await ReadAsync();

        Assert.Equal(GoldSealed, report.TotalFineValueGoldGrams);

        // The assertion that would fail if the report recomputed from the product card: the ring's own
        // card now answers 2,170, and the report has to be deaf to it.
        var ringToday = ProductCost.PureGoldOf(pieces[0]);
        Assert.Equal(RingCardToday, ringToday);
        Assert.NotEqual(GoldSealed - RingSealed + RingCardToday, report.TotalFineValueGoldGrams);
    }

    [RequiresDockerFact]
    public async Task APieceRungUpAtTheProductScreen_IsCountedLikeAnyOtherSale()
    {
        var (report, _) = await ReadAsync();

        // The whole point of sealing the has on the product row. This piece has no document anywhere,
        // so before the seal it contributed nothing and was reported as a gap for ever.
        Assert.Contains(report.Daily, d => d.FineValueGoldGrams == GoldSealed);
        Assert.Equal(GoldSealed, report.TotalFineValueGoldGrams);

        var karat14 = Assert.Single(report.ByPurity, p => p.Id == (int)Karat.Karat14);
        Assert.Equal(RingSealed + OffFisSealed + RerungSealed, karat14.TotalFineValueGoldGrams);
    }

    [RequiresDockerFact]
    public async Task ACancelledFissLeg_IsNeitherReadNorAddedToTheSaleThatReplacedIt()
    {
        var (report, _) = await ReadAsync();

        // Two figures exist for this piece: 1,714 on a cancelled document and 1,970 on the row, from the
        // sale that actually stands. The seal on the row wins, the dead leg is nowhere, and — the failure
        // a COALESCE prevents and a sum would not — the two are never added.
        Assert.Equal(GoldSealed, report.TotalFineValueGoldGrams);
        Assert.NotEqual(GoldSealed + RingSealed, report.TotalFineValueGoldGrams);
        Assert.NotEqual(GoldSealed - RerungSealed + RingSealed, report.TotalFineValueGoldGrams);
    }

    [RequiresDockerFact]
    public async Task APieceSoldOnAFis_IsCountedOnce_ThoughBothSealsHoldItsFigure()
    {
        var (report, _) = await ReadAsync();

        // The ring's row and the ring's leg both say 1,714 — the fiş door writes both, at one call. Seven
        // sales, not eleven, and the has counted once each.
        Assert.Equal(7, report.TotalSaleCount);
        Assert.Equal(GoldSealed, report.TotalFineValueGoldGrams);
        Assert.Equal(7, report.ByPurity.Sum(p => p.TotalSaleCount));
    }

    [RequiresDockerFact]
    public async Task SilverIsHasGumus_AndNeverJoinsTheGold()
    {
        var (report, _) = await ReadAsync();

        Assert.Equal(ChainSealed, report.TotalFineValueSilverGrams);
        Assert.Equal(GoldSealed, report.TotalFineValueGoldGrams);
    }

    [RequiresDockerFact]
    public async Task OnlyACardNobodyFinished_IsCountedRatherThanValued()
    {
        var (report, _) = await ReadAsync();

        // Seven pieces left the shop and exactly one has no has: the card with no işçilik on it. Every
        // other gram-based sale is sealed now, by one door or the other — which is what makes this count
        // a to-do list rather than a permanent shortfall.
        Assert.Equal(7, report.TotalSaleCount);
        Assert.Equal(1, report.UnvaluedSaleCount);
        Assert.Equal(GoldSealed, report.TotalFineValueGoldGrams);
    }

    [RequiresDockerFact]
    public async Task AWatchIsNotAGap_BecauseItCarriesNoHasByItsNature()
    {
        var (report, _) = await ReadAsync();

        // The watch is one of the seven sales and is not the unvalued one: a fixed-cost piece earns
        // money, and reporting it as a card somebody has to go and fix would be a false alarm on every
        // watch the shop ever sells.
        Assert.Equal(1, report.UnvaluedSaleCount);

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

        // 14K holds four pieces — the ring, the two rung up at the product screen and the unfinished
        // card — and carries the has of the three that could be valued.
        var karat14 = Assert.Single(report.ByPurity, p => p.Id == (int)Karat.Karat14);
        Assert.Equal(4, karat14.TotalSaleCount);
        Assert.Equal(RingSealed + OffFisSealed + RerungSealed, karat14.TotalFineValueGoldGrams);
    }

    [RequiresDockerFact]
    public async Task TheDailyGrain_TheRecordsAndThePulseRowsReadTheSameSeals()
    {
        var (report, _) = await ReadAsync();

        var day = Assert.Single(report.Daily);
        Assert.Equal(DateOnly.FromDateTime(SoldOn.UtcDateTime), day.Date);
        Assert.Equal(GoldSealed, day.FineValueGoldGrams);
        Assert.Equal(ChainSealed, day.FineValueSilverGrams);

        // All-time bests are folded out of that same series, so they cannot disagree with it.
        Assert.Equal(GoldSealed, report.Records.ByGold.Day?.FineValueGoldGrams);
        Assert.Equal(ChainSealed, report.Records.BySilver.Day?.FineValueSilverGrams);

        // The hour-of-day rhythm and the seller × category grid are separate groupings over the same
        // projection — one sale rung up outside the pulse windows would show here as a hole.
        Assert.Equal(GoldSealed, report.Hourly.Sum(h => h.FineValueGoldGrams));
        Assert.Equal(GoldSealed, report.Leaders.Sum(l => l.Month.FineValueGoldGrams));
    }

    [RequiresDockerFact]
    public async Task AMonthWithNothingSold_ReadsNoughtRatherThanAGap()
    {
        var (report, _) = await ReadAsync();

        // SUM over no valued row is NULL in SQL, and the twenty-four month grid is added up rather than
        // reported — so every bucket the shop did not trade in has to arrive as a figure, not a hole.
        Assert.Equal(SalesWindow.MonthCount, report.Monthly.Count);

        var sold = Assert.Single(report.Monthly, m => m.SaleCount > 0);
        Assert.Equal(GoldSealed, sold.FineValueGoldGrams);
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
