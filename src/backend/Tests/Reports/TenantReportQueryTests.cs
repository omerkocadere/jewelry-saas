using KuyumSmart.Application.Reports.Common;
using KuyumSmart.Application.Reports.GetTenantReport;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Stores;
using KuyumSmart.Domain.Tenants;
using KuyumSmart.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;

namespace KuyumSmart.Tests.Reports;

/// <summary>
/// The dashboard counts the case in the has a fiş would count it at.
/// </summary>
/// <remarks>
/// <para><b>Against a real server, because the whole figure is grouped SQL.</b>
/// <c>StockValuationTests</c> pins the per-piece arithmetic client-side, where it can be compared to
/// <see cref="ProductCost"/> exactly; what it cannot see is whether SQL Server adds those pieces up the
/// same way — a <c>SUM</c> over a <c>NULL</c>, a decimal scale truncated somewhere in the CASE, a
/// grouping that quietly drops the rows it cannot value. This walks the handler end to end and adds the
/// pieces up by hand on the other side.</para>
///
/// <para>One tenant, five pieces, and each one is a case: two valued gold, one valued silver, a watch with
/// no metal at all, and a gold card whose işçilik nobody filled in.</para>
/// </remarks>
[Collection(SqlServerCollection.Name)]
public class TenantReportQueryTests(SqlServerFixture fixture)
{
    /// <summary><see cref="FakeCurrentUser"/>'s tenant, stamped by hand on every row seeded below.</summary>
    private const int Tenant = 1;

    private static readonly DateTimeOffset Now = new(2026, 9, 19, 9, 0, 0, TimeSpan.Zero);

    /// <summary>Two grams of 14K at 272 milyem of labour: <c>(0,272 + 0,585) × 2,00 = 1,714</c>.</summary>
    private static readonly decimal RingHas = 1.714m;

    /// <summary>Ten grams of 22K at 150 milyem: <c>(0,150 + 0,916) × 10,00 = 10,660</c>.</summary>
    private static readonly decimal BraceletHas = 10.660m;

    /// <summary>Forty grams of 925 at 120 milyem: <c>(0,120 + 0,925) × 40,00 = 41,800</c> has gümüş.</summary>
    private static readonly decimal ChainHas = 41.800m;

    private sealed record Shelf(TenantReportDto Report, IReadOnlyList<Product> Stock);

    private static Product Card(
        int storeId,
        int categoryId,
        string code,
        MetalType? metal,
        Karat? purity,
        decimal? netWeight,
        decimal? workmanship,
        int agedDays,
        PricingMode mode = PricingMode.GramBased,
        FixedCostInfo? fixedCost = null
    ) =>
        new()
        {
            TenantId = Tenant,
            StoreId = storeId,
            CategoryId = categoryId,
            Code = code,
            State = ProductState.Active,
            Created = Now.AddDays(-agedDays),
            PricingMode = mode,
            MetalType = metal,
            Purity = purity,
            GrossWeight = netWeight,
            NetWeight = netWeight,
            Workmanship = workmanship,
            FixedCostInfo = fixedCost,
        };

    private async Task<Shelf> ReadAsync()
    {
        List<Product> stock;

        await using (var db = fixture.CreateContext())
        {
            // Each test owns the tables it reads: a product left behind by a neighbour would be stock
            // this tenant never bought. Cleared parent-last, because the container is shared with the
            // classes that write fişler and drawers — a sold product is referenced by its fiş line, and a
            // drawer by its branch.
            await db.SaleDocuments.ExecuteDeleteAsync();
            await db.Products.ExecuteDeleteAsync();
            await db.Vaults.ExecuteDeleteAsync();
            await db.Categories.ExecuteDeleteAsync();
            await db.PriceScreens.IgnoreQueryFilters().ExecuteDeleteAsync();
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

            stock =
            [
                Card(store.Id, rings.Id, "YUZ-0001", MetalType.Gold, Karat.Karat14, 2.00m, 0.272m, agedDays: 5),
                Card(store.Id, rings.Id, "YUZ-0002", MetalType.Gold, Karat.Karat22, 10.00m, 0.150m, agedDays: 200),
                Card(store.Id, rings.Id, "YUZ-0003", MetalType.Silver, Karat.Silver925, 40.00m, 0.120m, agedDays: 5),
                // The card nobody finished: a 14K ring with no işçilik on file, so no has at all.
                Card(store.Id, rings.Id, "YUZ-0004", MetalType.Gold, Karat.Karat14, 3.00m, null, agedDays: 5),
                Card(
                    store.Id,
                    watches.Id,
                    "SAT-0001",
                    null,
                    null,
                    null,
                    null,
                    agedDays: 5,
                    mode: PricingMode.FixedCost,
                    fixedCost: new FixedCostInfo(100m, DisplayCurrency.EUR)
                ),
            ];

            db.Products.AddRange(stock);
            await db.SaveChangesAsync();
        }

        await using var context = fixture.CreateContext();

        var handler = new GetTenantReportQueryHandler(context, new FixedTimeProvider(Now));
        var result = await handler.Handle(new GetTenantReportQuery(), CancellationToken.None);

        return new Shelf(result.Value, stock);
    }

    [RequiresDockerFact]
    public async Task TheHeadline_IsTheSumOfWhatEachPieceIsWorthOnAFis()
    {
        var (report, stock) = await ReadAsync();

        // Summed from ProductCost itself rather than from a literal: this is the assertion that would
        // fail if either side of the mirror moved. 1,714 + 10,660 = 12,374.
        var byThePiece = stock.Sum(p => ProductCost.PureGoldOf(p) ?? 0m);

        Assert.Equal(RingHas + BraceletHas, byThePiece);
        Assert.Equal(byThePiece, report.TotalFineCostGoldGrams);
    }

    [RequiresDockerFact]
    public async Task SilverIsHasGumus_AndNeverJoinsTheGold()
    {
        var (report, stock) = await ReadAsync();

        Assert.Equal(ChainHas, stock.Sum(p => ProductCost.PureSilverOf(p) ?? 0m));
        Assert.Equal(ChainHas, report.TotalFineCostSilverGrams);

        // The 41,800 g of has gümüş is nowhere in the gold figure — no rate converts one register into
        // the other, and a dashboard that added them would report silver the tenant could not sell as gold.
        Assert.Equal(RingHas + BraceletHas, report.TotalFineCostGoldGrams);
    }

    [RequiresDockerFact]
    public async Task TheCardNobodyFinished_IsCountedRatherThanValuedAtNought()
    {
        var (report, _) = await ReadAsync();

        // Five pieces on the shelf: three valued, one priced by the piece, one card to go and finish.
        Assert.Equal(5, report.TotalProducts);
        Assert.Equal(1, report.TotalFixedCostProducts);
        Assert.Equal(1, report.TotalIncompleteProducts);

        // Its three grams of 14K contribute nothing at all — not 1,755 g at the bare hallmark, and not a
        // nought dragging an average down. The tenant is told there is one card short instead.
        Assert.Equal(RingHas + BraceletHas, report.TotalFineCostGoldGrams);
    }

    [RequiresDockerFact]
    public async Task GrossWeightStaysPhysical_AndCountsTheUnfinishedCardsMetal()
    {
        var (report, _) = await ReadAsync();

        // The scale reading is not a valuation: it has no işçilik in it, and the unfinished card's three
        // grams are on the scale whatever else is missing from its record.
        Assert.Equal(2.00m + 10.00m + 3.00m, report.TotalGrossGoldGrams);
        Assert.Equal(40.00m, report.TotalGrossSilverGrams);
    }

    [RequiresDockerFact]
    public async Task EveryBreakdownAddsBackUpToTheHeadline()
    {
        var (report, _) = await ReadAsync();

        // Purity rows: 14K holds the one valued ring, 22K the bracelet, and the unfinished card sits in
        // the 14K row's product count while adding nothing to its has.
        Assert.Equal(
            [(14, 2, RingHas), (22, 1, BraceletHas)],
            report.GoldPurityDistribution.Select(p => (p.Purity, p.ProductCount, p.FineCostGrams))
        );
        Assert.Equal(
            [(925, 1, ChainHas)],
            report.SilverPurityDistribution.Select(p => (p.Purity, p.ProductCount, p.FineCostGrams))
        );

        // One store and one category hold all of it, so each breakdown has to come back to the same two
        // figures the headline does.
        Assert.Equal(RingHas + BraceletHas, report.StoreDistribution.Sum(s => s.FineCostGoldGrams));
        Assert.Equal(ChainHas, report.StoreDistribution.Sum(s => s.FineCostSilverGrams));
        Assert.Equal(RingHas + BraceletHas, report.CategoryDistribution.Sum(c => c.FineCostGoldGrams));
        Assert.Equal(ChainHas, report.CategoryDistribution.Sum(c => c.FineCostSilverGrams));

        // The shelf-age bands split the same case four ways: the bracelet has stood 200 days and sits in
        // the open-ended band, everything else in the first.
        Assert.Equal(RingHas, report.StockAgeBuckets[0].FineCostGoldGrams);
        Assert.Equal(ChainHas, report.StockAgeBuckets[0].FineCostSilverGrams);
        Assert.Equal(BraceletHas, report.StockAgeBuckets[3].FineCostGoldGrams);
        Assert.Equal(RingHas + BraceletHas, report.StockAgeBuckets.Sum(b => b.FineCostGoldGrams));
        Assert.Equal(report.TotalProducts, report.StockAgeBuckets.Sum(b => b.ProductCount));
    }

    [RequiresDockerFact]
    public async Task TheIntakeSeriesIsTheSameHasAsTheCase()
    {
        var (report, stock) = await ReadAsync();

        // Four pieces were taken in five days ago: the valued ring, the silver chain, the unfinished 14K
        // card and the watch. The day's has is the two of them that can be valued, at the same
        // (milyem + işçilik) the case above is counted at — and the unfinished card contributes nothing
        // here for the same reason it contributes nothing there.
        var today = report.DailyAdded.Single(d => d.Date == DateOnly.FromDateTime(Now.AddDays(-5).UtcDateTime));

        Assert.Equal(4, today.ProductCount);
        Assert.Equal(RingHas, today.FineCostGoldGrams);
        Assert.Equal(ChainHas, today.FineCostSilverGrams);

        // Not the metal alone, which is what this series used to carry: 5,00 g of 14K at its bare hallmark.
        Assert.NotEqual(5.00m * Karat.Karat14.GetFineness(), today.FineCostGoldGrams);

        // The bracelet stood 200 days, so it is on its own day and carries its own has. Every piece the
        // tenant holds is somewhere in this series, and the series adds back to the case.
        var intake = report.DailyAdded.Sum(d => d.FineCostGoldGrams);
        Assert.Equal(stock.Sum(p => ProductCost.PureGoldOf(p) ?? 0m), intake);
    }
}
