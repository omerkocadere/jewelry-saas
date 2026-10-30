using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Tests.Valuables;

/// <summary>
/// The worked example in <c>docs/VALUABLES-AND-VALUATION.md</c>, executed.
/// </summary>
/// <remarks>
/// <para>The document explains this layer by pricing one real counter transaction end to end. Prose
/// arithmetic rots quietly — a rounding rule changes, the numbers on the page stay put, and the
/// document starts teaching something the code no longer does. Running it keeps the explanation
/// honest.</para>
///
/// <para>The transaction is the one from the customer call that prompted this work: a 100,000 TL
/// three-piece set settled with cash, a card slip, two çeyrek and a handful of 22K scrap.</para>
/// </remarks>
public class WorkedExampleTests
{
    private const decimal GoldGramRate = 4000m;
    private const decimal ScrapBuyFineness = 0.890m;

    /// <summary>What this tenant pays for one çeyrek, in has grams. Twenty milyem under what it counts it as.</summary>
    private const decimal CeyrekBuyHas = 1.585m;

    private static decimal CeyrekHas =>
        GoldCoinCatalog.All.Single(c => c.Code == GoldCoinCatalog.CeyrekYeni).PureGoldGrams;

    /// <summary>A scrap line, composed the way <c>ValuationService.ValueScrapAsync</c> composes it.</summary>
    /// <remarks>The fine gold comes from <see cref="PureMetal.GoldGrams"/> — see <c>ValuationMathTests.Scrap</c>.</remarks>
    private static ValuationResult Scrap(Karat purity, decimal grams, decimal payableFineness, decimal gramRate) =>
        ValuationMath.Metal(grams, payableFineness, gramRate, PureMetal.GoldGrams(purity, grams));

    /// <summary>A coin line, composed the way <c>ValuationService.ValueCoinAsync</c> composes it.</summary>
    private static ValuationResult Coins(decimal count, decimal payableHas) =>
        ValuationMath.Coin(CeyrekHas, payableHas, count, GoldGramRate);

    [Fact]
    public void TwoCeyrek_PriceOnTheTenantsBuyingMultiplier_AndBookWhatItCountsThemAs()
    {
        // A sarraf prices sarrafiye in has: 1,585 has a piece at 4,000/g is 6,340.00. The drawer books
        // 1,605 a piece — the board's figure, not the 1.606664 g the metal assays to — so the tenant keeps
        // 20 milyem a coin the moment they cross the counter.
        var tender = Coins(2m, CeyrekBuyHas);

        Assert.Equal(6340.00m, tender.UnitPrice);
        Assert.Equal(12_680.00m, tender.Amount);
        Assert.Equal(3.210m, tender.PureGoldGrams);
    }

    [Fact]
    public void ScrapChain_IsPaidAt890_AndBookedAt916()
    {
        var tender = Scrap(Karat.Karat22, grams: 28.25m, ScrapBuyFineness, GoldGramRate);

        Assert.Equal(3560.00m, tender.UnitPrice);
        Assert.Equal(100_570.00m, tender.Amount);
        Assert.Equal(25.877m, tender.PureGoldGrams);
    }

    [Fact]
    public void TheMilyemSpread_IsTheTenantsMarginOnTheChain()
    {
        var paid = Scrap(Karat.Karat22, 28.25m, ScrapBuyFineness, GoldGramRate);
        var atHallmark = Scrap(Karat.Karat22, 28.25m, KaratFineness.Karat22Fineness, GoldGramRate);

        // Same 25.877 g into the drawer either way; 2,938 TL less out of it.
        Assert.Equal(paid.PureGoldGrams, atHallmark.PureGoldGrams);
        Assert.Equal(2938.00m, atHallmark.Amount - paid.Amount);
    }

    [Fact]
    public void TheCoinSpread_IsTheTenantsMarginOnThePieces()
    {
        // The coin's counterpart of the milyem spread, and the reason both sides are stored: the two
        // çeyrek book 3.210 g whichever multiplier priced them, and cost 80 TL less at the buying one.
        var paid = Coins(2m, CeyrekBuyHas);
        var atTheBoard = Coins(2m, CeyrekHas);

        Assert.Equal(paid.PureGoldGrams, atTheBoard.PureGoldGrams);
        Assert.Equal(160.00m, atTheBoard.Amount - paid.Amount);
    }

    [Fact]
    public void TheDocument_CollectsMoreThanTheSale_AndOwesTheDifferenceBack()
    {
        const decimal saleTotal = 100_000m;
        const decimal cash = 50_000m;
        const decimal card = 25_000m;

        var coins = Coins(2m, CeyrekBuyHas);
        var scrap = Scrap(Karat.Karat22, 28.25m, ScrapBuyFineness, GoldGramRate);

        var collected = cash + card + coins.Amount!.Value + scrap.Amount!.Value;
        var pureGoldIn = coins.PureGoldGrams + scrap.PureGoldGrams;

        Assert.Equal(188_250.00m, collected);
        Assert.Equal(29.087m, pureGoldIn);
        Assert.Equal(88_250.00m, collected - saleTotal);
    }
}
