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

    /// <summary>The provider's bid for a yeni çeyrek, 2026-05-22 capture. Quoted, not computed.</summary>
    private const decimal CeyrekBid = 10_803m;

    /// <summary>How far under that bid this shop buys.</summary>
    private const decimal CeyrekBuyMargin = 1m;

    private static decimal CeyrekPureGold =>
        GoldCoinCatalog.All.Single(c => c.Code == GoldCoinCatalog.CeyrekYeni).PureGoldGrams;

    /// <summary>A scrap line, composed the way <c>ValuationService.ValueScrapAsync</c> composes it.</summary>
    /// <remarks>The fine gold comes from <see cref="PureMetal.GoldGrams"/> — see <c>ValuationMathTests.Scrap</c>.</remarks>
    private static ValuationResult Scrap(Karat purity, decimal grams, decimal payableFineness, decimal gramRate) =>
        ValuationMath.Scrap(grams, payableFineness, gramRate, PureMetal.GoldGrams(purity, grams));

    [Fact]
    public void TwoCeyrek_PriceOffTheMarketQuote_AndBookTheirFullMetal()
    {
        // 10,803 less the shop's 1% is 10,694.97 a piece. Note what it is *not*: the gold in a çeyrek
        // is 1.606664 g, which at 4,000/g would be 6,426.66 — the market pays two thirds more for the
        // minting, and no arithmetic over the weight recovers that.
        var tender = ValuationMath.Coin(CeyrekPureGold, 2m, CeyrekBid, CeyrekBuyMargin, ValuationSide.Buy);

        Assert.Equal(10_694.97m, tender.UnitPrice);
        Assert.Equal(21_389.94m, tender.Amount);
        Assert.Equal(3.213328m, tender.PureGoldGrams);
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
    public void TheMilyemSpread_IsTheShopsMarginOnTheChain()
    {
        var paid = Scrap(Karat.Karat22, 28.25m, ScrapBuyFineness, GoldGramRate);
        var atHallmark = Scrap(Karat.Karat22, 28.25m, KaratFineness.Karat22Fineness, GoldGramRate);

        // Same 25.877 g into the drawer either way; 2,938 TL less out of it.
        Assert.Equal(paid.PureGoldGrams, atHallmark.PureGoldGrams);
        Assert.Equal(2938.00m, atHallmark.Amount - paid.Amount);
    }

    [Fact]
    public void TheDocument_CollectsMoreThanTheSale_AndOwesTheDifferenceBack()
    {
        const decimal saleTotal = 100_000m;
        const decimal cash = 50_000m;
        const decimal card = 25_000m;

        var coins = ValuationMath.Coin(CeyrekPureGold, 2m, CeyrekBid, CeyrekBuyMargin, ValuationSide.Buy);
        var scrap = Scrap(Karat.Karat22, 28.25m, ScrapBuyFineness, GoldGramRate);

        var collected = cash + card + coins.Amount!.Value + scrap.Amount!.Value;
        var pureGoldIn = coins.PureGoldGrams + scrap.PureGoldGrams;

        Assert.Equal(196_959.94m, collected);
        Assert.Equal(29.090328m, pureGoldIn);
        Assert.Equal(96_959.94m, collected - saleTotal);
    }
}
