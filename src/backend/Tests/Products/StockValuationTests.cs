using KuyumSmart.Application.Products.Common;
using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Stores;
using KuyumSmart.Domain.Valuables;
using KuyumSmart.Infrastructure.Data;
using KuyumSmart.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;

namespace KuyumSmart.Tests.Products;

/// <summary>
/// The dashboard values a piece exactly as a fiş does.
/// </summary>
/// <remarks>
/// <para><b>What this pins.</b> The tenant report counts the case in has, and since the tenant asked for
/// işçilik to travel with the metal that has is the <i>valuation</i> has — the same
/// <c>NetGram × (Milyem + İşçilik)</c> <see cref="ProductCost"/> answers with and
/// <c>FineValuation.OfProduct</c> puts on a fiş leg. The report cannot call
/// <see cref="ProductCost"/>: the fineness table is a <c>FrozenDictionary</c> and the figure is summed
/// in SQL over the whole case. So the arithmetic is mirrored as a ternary chain, and mirrored tables
/// drift — a karat added to <see cref="Karat"/> and forgotten in the chain compiles clean and silently
/// reports no has for every piece at that hallmark.</para>
///
/// <para><b>Both sides, one assertion.</b> Every case below runs
/// <c>StockValuation.Measure</c> over a real <see cref="Product"/> and compares the row it produces
/// against <see cref="ProductCost"/> called on that same product. It fails if either side changes: drop
/// the işçilik from the chain and the values diverge; drop it from <see cref="ProductCost"/> and they
/// diverge the other way.</para>
///
/// <para><b>Run client-side on purpose.</b> <c>Measure</c> is an ordinary LINQ projection over scalar
/// columns, so it evaluates over an array — which is what lets the comparison against
/// <see cref="ProductCost"/> be exact rather than approximate, with no server and no rounding policy in
/// between. That also makes this the pin for the fineness mirror itself: <b>this chain is the only
/// remaining one in a report</b> (the sales report reads a sealed figure now and mirrors nothing), and
/// the other survivor, <c>GetProductsQueryHandler.PriceSortExpression</c>, folds its fineness into a
/// price, so <c>FinenessChains</c> lifts the chain back out of it instead. The SQL half is pinned
/// separately, below.</para>
/// </remarks>
public class StockValuationTests
{
    private static readonly Category Ring = new() { Code = "YUZ", Name = "Yüzük" };
    private static readonly Store Branch = new() { TenantId = 1, Name = "Avcılar" };

    /// <summary>
    /// A card with every field filled in. Two grams, 272 milyem of labour — the ring the profit model's
    /// own worked example is written around.
    /// </summary>
    private static Product Card(
        MetalType? metal,
        Karat? purity,
        decimal? netWeight = 2.00m,
        decimal? workmanship = 0.272m,
        PricingMode mode = PricingMode.GramBased
    ) =>
        new()
        {
            TenantId = 1,
            Code = "YUZ-0001",
            Category = Ring,
            Store = Branch,
            PricingMode = mode,
            MetalType = metal,
            Purity = purity,
            GrossWeight = netWeight,
            NetWeight = netWeight,
            Workmanship = workmanship,
        };

    private static StockValuation.ValuedStock Measure(Product product) =>
        StockValuation.Measure(new[] { product }.AsQueryable()).Single();

    /// <summary>What the row says the piece is worth, at the module's fine-gram precision.</summary>
    /// <remarks>
    /// The row is deliberately unrounded — one rounding per case, not one per piece — so the comparison
    /// has to apply the same rounding <see cref="ProductCost"/> applies before it answers.
    /// </remarks>
    private static decimal? Rounded(decimal? fineGrams) =>
        fineGrams is { } grams ? ValuationMath.RoundFineGrams(grams) : null;

    public static TheoryData<Karat> GoldKarats() => [.. KaratFineness.GoldKarats];

    public static TheoryData<Karat> SilverPurities() => [.. KaratFineness.SilverKarats];

    [Theory]
    [MemberData(nameof(GoldKarats))]
    public void AGoldPiece_IsWorthWhatTheFisCountsIt(Karat purity)
    {
        var ring = Card(MetalType.Gold, purity);

        var row = Measure(ring);

        Assert.Equal(ProductCost.PureGoldOf(ring), Rounded(row.FineGold));
        // Has altın and has gümüş are separate registers; nothing converts one into the other.
        Assert.Null(row.FineSilver);
    }

    [Theory]
    [MemberData(nameof(SilverPurities))]
    public void ASilverPiece_IsWorthWhatTheFisCountsIt_InHasGumus(Karat purity)
    {
        var bracelet = Card(MetalType.Silver, purity, netWeight: 40.00m, workmanship: 0.120m);

        var row = Measure(bracelet);

        Assert.Equal(ProductCost.PureSilverOf(bracelet), Rounded(row.FineSilver));
        Assert.Null(row.FineGold);
    }

    [Fact]
    public void TheWorkedExample_ReadsAsTheTenantReadsIt()
    {
        // (0,272 + 0,585) × 2,00 = 1,714 — the figure on the product card, on the fiş leg, and now in
        // the dashboard's headline. The same ring contributed 1,170 before işçilik travelled with it,
        // which is the whole change: about 46% more has in the case, on this piece.
        //
        // A counterweight to the two theories above: they would both pass if the chain and ProductCost
        // were wrong in the same direction.
        Assert.Equal(1.714m, Rounded(Measure(Card(MetalType.Gold, Karat.Karat14)).FineGold));
    }

    [Fact]
    public void AFixedCostPiece_HasNoHasAtAll()
    {
        // A watch carries no metal, so it carries no has in either register — its cost is money, in its
        // own currency, and so is its profit.
        var watch = Card(null, null, netWeight: null, workmanship: null, mode: PricingMode.FixedCost);

        var row = Measure(watch);

        Assert.Null(row.FineGold);
        Assert.Null(row.FineSilver);
        Assert.False(row.Incomplete);
    }

    /// <summary>Every field a valuation needs, named one at a time.</summary>
    /// <remarks>
    /// Field names rather than built cards, so each case gets a readable name in the runner's output — a
    /// <see cref="Product"/> is not serializable and would come back as one unnamed theory row.
    /// </remarks>
    public static TheoryData<string> MissingFields() => ["metal", "ayar", "netWeight", "işçilik"];

    [Theory]
    [MemberData(nameof(MissingFields))]
    public void AHalfFilledCard_IsUnvaluedAndSaysSo(string missing)
    {
        var product = missing switch
        {
            "metal" => Card(null, Karat.Karat14),
            "ayar" => Card(MetalType.Gold, null),
            "netWeight" => Card(MetalType.Gold, Karat.Karat14, netWeight: null),
            _ => Card(MetalType.Gold, Karat.Karat14, workmanship: null),
        };

        var row = Measure(product);

        // Null rather than zero, on both sides: a card nobody finished must lower no total, and must not
        // report the piece as free either.
        Assert.Null(ProductCost.PureGoldOf(product));
        Assert.Null(ProductCost.PureSilverOf(product));
        Assert.Null(row.FineGold);
        Assert.Null(row.FineSilver);

        // And it is counted, so the page can say how much of the case it could not value. `missing` names
        // which field was dropped, for the test name in the runner's output.
        Assert.True(row.Incomplete, missing);
    }

    [Fact]
    public void AMissingScaleWeight_IsAFaultToo_ThoughTheHasSurvivesIt()
    {
        // Gross weight feeds the tartı column rather than the has one, so the piece is still valued —
        // and still a card somebody has to finish.
        var ring = Card(MetalType.Gold, Karat.Karat14);
        ring.GrossWeight = null;

        var row = Measure(ring);

        Assert.Equal(ProductCost.PureGoldOf(ring), Rounded(row.FineGold));
        Assert.Null(row.GrossGold);
        Assert.True(row.Incomplete);
    }

    [Fact]
    public void AHallmarkFromTheOtherMetal_IsValuedExactlyAsTheFisWouldValueIt()
    {
        // 925 filed as gold. The validator refuses it on every write, so this can only reach the shelf as
        // an import or a row predating the rule — and when it does, the dashboard has to read it the way
        // the fiş will. Disagreeing here would make the report a second opinion about the same piece.
        var oddity = Card(MetalType.Gold, Karat.Silver925);

        var row = Measure(oddity);

        Assert.Equal(ProductCost.PureGoldOf(oddity), Rounded(row.FineGold));
        Assert.NotNull(row.FineGold);
    }

    // ============================================================
    // The SQL half
    // ============================================================

    /// <summary>The shelf-age grain: bucket by creation date, sum the two registers.</summary>
    private static string AgeBandSql(ApplicationDbContext db) =>
        StockValuation
            .Measure(db.Products.AsNoTracking().Where(p => p.State == ProductState.Active))
            .GroupBy(x => x.Created.Year)
            .Select(g => new
            {
                Band = g.Key,
                ProductCount = g.Count(),
                FineGold = g.Sum(x => x.FineGold),
                FineSilver = g.Sum(x => x.FineSilver),
            })
            .ToQueryString();

    [Fact]
    public void TheValuationIsSummedByTheServer_NotByTheHandler()
    {
        // The whole reason the arithmetic is mirrored instead of borrowed: a case of several thousand
        // pieces must not travel to the handler to be added up. If this ever came back without the
        // multiplication in it, EF had started evaluating the projection client-side and the report had
        // quietly become a full table read.
        using var db = ModelOnlyContext.Create();

        var sql = AgeBandSql(db);

        Assert.Contains("SUM(", sql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("[p].[Workmanship]", sql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("[p].[NetWeight]", sql, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void AnAggregationThatReadsNoNames_PaysForNoJoin()
    {
        // `Measure` is one wide projection every aggregation on the page composes on, which is only
        // affordable because EF drops the members a given aggregation never touches. The shelf-age bands
        // read neither the category nor the store, and this is the unbounded read on the page — two joins
        // it does not need would be carried across a tenant's entire active stock.
        //
        // A query-pipeline behaviour rather than a language guarantee, so it is pinned rather than
        // trusted: an EF upgrade is free to change it with no build error. Same claim, same reasoning, as
        // SalesProjectionTests.
        using var db = ModelOnlyContext.Create();

        var sql = AgeBandSql(db);

        Assert.DoesNotContain("JOIN", sql, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Categories", sql, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Stores", sql, StringComparison.OrdinalIgnoreCase);
    }
}
