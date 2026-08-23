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
    private const decimal CeyrekPremiumPercent = -2m;
    private const decimal ScrapBuyFineness = 0.890m;

    private static decimal CeyrekPureGold =>
        GoldCoinCatalog.All.Single(c => c.Code == GoldCoinCatalog.CeyrekYeni).PureGoldGrams;

    [Fact]
    public void TwoCeyrek_PriceUnderMelt_AndBookTheirFullMetal()
    {
        var tender = ValuationMath.Coin(CeyrekPureGold, count: 2m, CeyrekPremiumPercent, GoldGramRate);

        Assert.Equal(6298.12m, tender.UnitPrice);
        Assert.Equal(12_596.24m, tender.Amount);
        Assert.Equal(3.213328m, tender.PureGoldGrams);
    }

    [Fact]
    public void ScrapChain_IsPaidAt890_AndBookedAt916()
    {
        var tender = ValuationMath.Metal(Karat.Karat22, grams: 28.25m, ScrapBuyFineness, GoldGramRate);

        Assert.Equal(3560.00m, tender.UnitPrice);
        Assert.Equal(100_570.00m, tender.Amount);
        Assert.Equal(25.877m, tender.PureGoldGrams);
    }

    [Fact]
    public void TheMilyemSpread_IsTheShopsMarginOnTheChain()
    {
        var paid = ValuationMath.Metal(Karat.Karat22, 28.25m, ScrapBuyFineness, GoldGramRate);
        var atHallmark = ValuationMath.Metal(Karat.Karat22, 28.25m, KaratFineness.Karat22Fineness, GoldGramRate);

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

        var coins = ValuationMath.Coin(CeyrekPureGold, 2m, CeyrekPremiumPercent, GoldGramRate);
        var scrap = ValuationMath.Metal(Karat.Karat22, 28.25m, ScrapBuyFineness, GoldGramRate);

        var collected = cash + card + coins.Amount + scrap.Amount;
        var pureGoldIn = coins.PureGoldGrams + scrap.PureGoldGrams;

        Assert.Equal(188_166.24m, collected);
        Assert.Equal(29.090328m, pureGoldIn);
        Assert.Equal(88_166.24m, collected - saleTotal);
    }
}
