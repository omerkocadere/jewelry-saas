using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Tests.Valuables;

/// <summary>
/// Pins how a valuable is turned into money and into fine gold.
/// </summary>
/// <remarks>
/// <para><b>The load-bearing distinction:</b> what a shop <i>pays</i> for metal and what the metal
/// <i>is</i> are two different numbers, and both have to come out of one valuation. A jeweler buys
/// 22K scrap at around 890‰ rather than its 916‰ hallmark — that gap is the margin. Price the scrap
/// at 916 and the shop buys at a loss; book the stock at 890 and the vault's has total drifts below
/// the metal actually in the drawer. Every test here exists to keep those two apart.</para>
///
/// <para>Pure arithmetic, no rates fetched and no tenant read — the service layer supplies both.</para>
/// </remarks>
public class ValuationMathTests
{
    /// <summary>A round gram rate so the arithmetic in each case stays checkable by eye.</summary>
    private const decimal GramRate = 4000m;

    [Fact]
    public void Metal_PricesOnThePayableFineness()
    {
        // 10 g of 22K bought at 890‰ → 8.9 g payable × 4000 = 35,600, i.e. 3,560/g.
        var result = ValuationMath.Metal(Karat.Karat22, grams: 10m, payableFineness: 0.890m, GramRate);

        Assert.Equal(3560m, result.UnitPrice);
        Assert.Equal(35600m, result.Amount);
    }

    [Fact]
    public void Metal_BooksStockOnTheNominalFineness()
    {
        // Same purchase: 10 g of 22K really is 9.16 g of fine gold, whatever was paid for it.
        var result = ValuationMath.Metal(Karat.Karat22, grams: 10m, payableFineness: 0.890m, GramRate);

        Assert.Equal(9.16m, result.PureGoldGrams);
    }

    [Fact]
    public void Metal_AtNominalFineness_PaysForEveryGramItBooks()
    {
        // Bullion is assayed, so a bar is bought at its hallmark — payable and nominal coincide.
        var result = ValuationMath.Metal(Karat.Karat24, grams: 5m, payableFineness: 0.999m, GramRate);

        Assert.Equal(4.995m, result.PureGoldGrams);
        Assert.Equal(4.995m * GramRate, result.Amount);
    }

    [Fact]
    public void Metal_PayingUnderTheHallmark_IsTheShopsMargin()
    {
        var nominal = ValuationMath.Metal(Karat.Karat22, 100m, KaratFineness.Karat22Fineness, GramRate);
        var discounted = ValuationMath.Metal(Karat.Karat22, 100m, 0.890m, GramRate);

        // Same metal in the drawer either way…
        Assert.Equal(nominal.PureGoldGrams, discounted.PureGoldGrams);
        // …but less money out the door. 2.6 g of has per 100 g, at 4000/g.
        Assert.Equal(10400m, nominal.Amount - discounted.Amount);
    }

    [Fact]
    public void Metal_ReportsTheRateItUsed()
    {
        Assert.Equal(GramRate, ValuationMath.Metal(Karat.Karat22, 10m, 0.890m, GramRate).RateUsed);
    }

    [Fact]
    public void Metal_OfNothing_IsWorthNothing()
    {
        var result = ValuationMath.Metal(Karat.Karat22, grams: 0m, payableFineness: 0.890m, GramRate);

        Assert.Equal(0m, result.Amount);
        Assert.Equal(0m, result.PureGoldGrams);
    }

    [Fact]
    public void Metal_PricesSilverOffTheSilverRate()
    {
        // The caller passes whichever metal's gram rate applies; the maths does not care which.
        var result = ValuationMath.Metal(Karat.Silver925, grams: 100m, payableFineness: 0.900m, gramRate: 40m);

        Assert.Equal(3600m, result.Amount);
        Assert.Equal(92.5m, result.PureGoldGrams);
    }

    [Fact]
    public void Coin_PricesOffItsFineGoldPlusThePremium()
    {
        // A çeyrek holds 1.606664 g of fine gold. At 4000/g that is 6,426.656 before premium;
        // with 3% it is 6,619.46 (rounded to the kuruş).
        var result = ValuationMath.Coin(pureGoldGramsPerCoin: 1.606664m, count: 1m, premiumPercent: 3m, GramRate);

        Assert.Equal(6619.46m, result.UnitPrice);
    }

    [Fact]
    public void Coin_MultipliesByTheCount()
    {
        // The two çeyrek the customer handed over in the Nasip call.
        var one = ValuationMath.Coin(1.606664m, count: 1m, premiumPercent: 3m, GramRate);
        var two = ValuationMath.Coin(1.606664m, count: 2m, premiumPercent: 3m, GramRate);

        Assert.Equal(one.UnitPrice, two.UnitPrice);
        Assert.Equal(one.Amount * 2, two.Amount);
        Assert.Equal(1.606664m * 2, two.PureGoldGrams);
    }

    [Fact]
    public void Coin_WithNoPremium_IsWorthItsMelt()
    {
        var result = ValuationMath.Coin(1.606664m, count: 1m, premiumPercent: 0m, GramRate);

        Assert.Equal(Math.Round(1.606664m * GramRate, 2), result.UnitPrice);
    }

    [Fact]
    public void Coin_WithANegativePremium_IsBoughtUnderMelt()
    {
        // Shops buy coins below melt as readily as they sell above it; the sign carries the side.
        var under = ValuationMath.Coin(1.606664m, 1m, premiumPercent: -2m, GramRate);
        var melt = ValuationMath.Coin(1.606664m, 1m, premiumPercent: 0m, GramRate);

        Assert.True(under.UnitPrice < melt.UnitPrice);
    }

    [Fact]
    public void Coin_BooksTheFineGoldItActuallyHolds()
    {
        // The premium is what the market pays for a minted piece — it is not extra metal.
        var result = ValuationMath.Coin(1.606664m, count: 5m, premiumPercent: 12m, GramRate);

        Assert.Equal(1.606664m * 5, result.PureGoldGrams);
    }

    [Fact]
    public void Cash_InTheDisplayCurrency_IsItsOwnValue()
    {
        var result = ValuationMath.Cash(50_000m, rate: 1m);

        Assert.Equal(1m, result.UnitPrice);
        Assert.Equal(50_000m, result.Amount);
        Assert.Equal(0m, result.PureGoldGrams);
    }

    [Fact]
    public void Cash_InForeignCurrency_ConvertsAtTheGivenRate()
    {
        // "Sana doları 41'den alayım" — the rate is a negotiated number, not a lookup.
        var result = ValuationMath.Cash(1_000m, rate: 41m);

        Assert.Equal(41_000m, result.Amount);
        Assert.Equal(0m, result.PureGoldGrams);
    }

    [Fact]
    public void Amounts_AreRoundedToTheMinorUnit()
    {
        // A line's amount is what gets posted to a drawer and a ledger; it cannot carry fractions of
        // a kuruş into a sum that has to balance.
        var result = ValuationMath.Metal(Karat.Karat22, grams: 3.33m, payableFineness: 0.8905m, gramRate: 4123.77m);

        Assert.Equal(Math.Round(result.Amount, 2), result.Amount);
        Assert.Equal(Math.Round(result.UnitPrice, 2), result.UnitPrice);
    }

    [Fact]
    public void Amount_IsTheUnitPriceTimesTheQuantity()
    {
        // The operator sees and can overwrite the unit price, so the line has to read as
        // price × quantity. Deriving the amount from an unrounded intermediate instead would print a
        // line whose own arithmetic does not check out.
        var result = ValuationMath.Metal(Karat.Karat22, grams: 7.77m, payableFineness: 0.8905m, gramRate: 4123.77m);

        Assert.Equal(Math.Round(result.UnitPrice * 7.77m, 2), result.Amount);
    }
}
