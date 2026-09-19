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

    /// <summary>
    /// A scrap line composed exactly the way <c>ValuationService.ValueScrapAsync</c> composes it.
    /// </summary>
    /// <remarks>
    /// <b>The fine gold comes from <see cref="PureMetal.GoldGrams"/>, not from the hallmark passed to
    /// the maths.</b> That is the composition under test: the service books the same figure on its
    /// unquoted path, and pinning the pair here means a future signature change cannot quietly give
    /// the two paths two answers.
    /// </remarks>
    private static ValuationResult Scrap(Karat purity, decimal grams, decimal payableFineness, decimal gramRate) =>
        ValuationMath.Scrap(grams, payableFineness, gramRate, PureMetal.GoldGrams(purity, grams));

    [Fact]
    public void Scrap_PricesOnThePayableFineness()
    {
        // 10 g of 22K bought at 890‰ → 8.9 g payable × 4000 = 35,600, i.e. 3,560/g.
        var result = Scrap(Karat.Karat22, grams: 10m, payableFineness: 0.890m, GramRate);

        Assert.Equal(3560m, result.UnitPrice);
        Assert.Equal(35600m, result.Amount);
    }

    [Fact]
    public void Scrap_BooksStockOnTheNominalFineness()
    {
        // Same purchase: 10 g of 22K really is 9.16 g of fine gold, whatever was paid for it.
        var result = Scrap(Karat.Karat22, grams: 10m, payableFineness: 0.890m, GramRate);

        Assert.Equal(9.16m, result.PureGoldGrams);
    }

    [Fact]
    public void Scrap_AtNominalFineness_PaysForEveryGramItBooks()
    {
        // Bought at exactly the hallmark: payable and nominal coincide, so the money and the metal
        // describe the same five grams and the shop's margin on the line is nothing. Off the constant
        // rather than a literal — the figure moved once already, when 24K settled at 995.
        var result = Scrap(Karat.Karat24, grams: 5m, KaratFineness.Karat24Fineness, GramRate);

        Assert.Equal(4.975m, result.PureGoldGrams);
        Assert.Equal(4.975m * GramRate, result.Amount);
    }

    [Fact]
    public void Scrap_PayingUnderTheHallmark_IsTheShopsMargin()
    {
        var nominal = Scrap(Karat.Karat22, 100m, KaratFineness.Karat22Fineness, GramRate);
        var discounted = Scrap(Karat.Karat22, 100m, 0.890m, GramRate);

        // Same metal in the drawer either way…
        Assert.Equal(nominal.PureGoldGrams, discounted.PureGoldGrams);
        // …but less money out the door. 2.6 g of has per 100 g, at 4000/g.
        Assert.Equal(10400m, nominal.Amount - discounted.Amount);
    }

    [Fact]
    public void Scrap_ReportsTheRateItUsed()
    {
        Assert.Equal(GramRate, Scrap(Karat.Karat22, 10m, 0.890m, GramRate).RateUsed);
    }

    [Fact]
    public void Scrap_OfNothing_IsWorthNothing()
    {
        var result = Scrap(Karat.Karat22, grams: 0m, payableFineness: 0.890m, GramRate);

        Assert.Equal(0m, result.Amount);
        Assert.Equal(0m, result.PureGoldGrams);
    }

    /// <summary>Has grams a çeyrek counts for — what the board settles it at, not what its metal assays to.</summary>
    private const decimal CeyrekHas = 1.605m;

    /// <summary>What this shop pays for one çeyrek, in has grams. Twenty milyem under what it counts it as.</summary>
    private const decimal CeyrekBuyHas = 1.585m;

    /// <summary>And what it charges for one. Twenty milyem over.</summary>
    private const decimal CeyrekSellHas = 1.625m;

    [Fact]
    public void Coin_WithNoSpread_PricesAtWhatItCountsThePieceAs()
    {
        // A shop that has set nothing trades a çeyrek at exactly the board's figure: 1.605 × 4000. It
        // makes no margin and can never accidentally trade at a loss — the same reasoning as the
        // hallmark fallback on scrap.
        var result = ValuationMath.Coin(CeyrekHas, CeyrekHas, count: 1m, GramRate);

        Assert.Equal(6420.00m, result.UnitPrice);
    }

    [Fact]
    public void Coin_Buying_PricesOnTheBuyingMultiplier()
    {
        // 1.585 × 4000 = 6,340.00. The shop pays for less has than it books, and that gap is the profit.
        var result = ValuationMath.Coin(CeyrekHas, CeyrekBuyHas, count: 1m, GramRate);

        Assert.Equal(6340.00m, result.UnitPrice);
    }

    [Fact]
    public void Coin_Selling_PricesOnTheSellingMultiplier()
    {
        // 1.625 × 4000 = 6,500.00, and the same 20 milyem the other way.
        var result = ValuationMath.Coin(CeyrekHas, CeyrekSellHas, count: 1m, GramRate);

        Assert.Equal(6500.00m, result.UnitPrice);
    }

    [Fact]
    public void Coin_TheTwoMultipliers_WidenTheSpreadOnBothSides()
    {
        // One figure per side, each outside what the piece is counted as. A sign would be a second and
        // contradictory answer to a question the column name already settles.
        var buy = ValuationMath.Coin(CeyrekHas, CeyrekBuyHas, 1m, GramRate);
        var sell = ValuationMath.Coin(CeyrekHas, CeyrekSellHas, 1m, GramRate);
        var counted = ValuationMath.Coin(CeyrekHas, CeyrekHas, 1m, GramRate);

        Assert.True(buy.UnitPrice < counted.UnitPrice);
        Assert.True(sell.UnitPrice > counted.UnitPrice);
    }

    [Fact]
    public void Coin_MultipliesByTheCount()
    {
        // The two çeyrek the customer handed over in the Nasip call.
        var one = ValuationMath.Coin(CeyrekHas, CeyrekBuyHas, 1m, GramRate);
        var two = ValuationMath.Coin(CeyrekHas, CeyrekBuyHas, 2m, GramRate);

        Assert.Equal(one.UnitPrice, two.UnitPrice);
        Assert.Equal(one.Amount * 2, two.Amount);
        Assert.Equal(CeyrekHas * 2, two.PureGoldGrams);
    }

    [Fact]
    public void Coin_BooksWhatItCountsThePieceAs_WhateverThePrice()
    {
        // Price and metal move independently. The spread is money; it never becomes gold in a drawer.
        var cheap = ValuationMath.Coin(CeyrekHas, CeyrekBuyHas, 5m, GramRate);
        var dear = ValuationMath.Coin(CeyrekHas, CeyrekSellHas, 5m, GramRate);

        Assert.Equal(CeyrekHas * 5, cheap.PureGoldGrams);
        Assert.Equal(cheap.PureGoldGrams, dear.PureGoldGrams);
    }

    [Fact]
    public void Coin_RecordsTheHasGramRateItWasPricedOff()
    {
        // The only market figure that took part in this price. A provider's coin quote is read nowhere
        // any more: a sarraf prices sarrafiye in has, and so does this.
        var result = ValuationMath.Coin(CeyrekHas, CeyrekSellHas, 1m, GramRate);

        Assert.Equal(GramRate, result.RateUsed);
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
        var result = Scrap(Karat.Karat22, grams: 3.33m, payableFineness: 0.8905m, gramRate: 4123.77m);

        Assert.Equal(Math.Round(result.Amount!.Value, 2), result.Amount);
        Assert.Equal(Math.Round(result.UnitPrice!.Value, 2), result.UnitPrice);
    }

    [Fact]
    public void Amount_IsTheUnitPriceTimesTheQuantity()
    {
        // The operator sees and can overwrite the unit price, so the line has to read as
        // price × quantity. Deriving the amount from an unrounded intermediate instead would print a
        // line whose own arithmetic does not check out.
        var result = Scrap(Karat.Karat22, grams: 7.77m, payableFineness: 0.8905m, gramRate: 4123.77m);

        Assert.Equal(Math.Round(result.UnitPrice!.Value * 7.77m, 2), result.Amount);
    }

    [Fact]
    public void SilverBullion_IsExactlyTheQuote()
    {
        // 999 is the silver quote's own basis (GUMUS_TL is a gram of fine silver), so a bar lands on
        // the quoted price with no fineness in between — the arithmetic that cost ~27 lira a gram on
        // gold before Bullion stopped doing it.
        var result = ValuationMath.SilverBullion(grams: 1m, gramRate: 74.20m);

        Assert.Equal(74.20m, result.UnitPrice);
        Assert.Equal(74.20m, result.RateUsed);
    }

    [Fact]
    public void SilverBullion_PaysMoreThanScrapForTheSameGram()
    {
        // The reason SilverBar exists. A 999 ingot booked as hurda is paid at the shop's milyem —
        // here 0.930 against a metal quote of 74.20 — which is a discount that belongs to alloy of
        // unknown provenance, not to a stamped bar.
        var bar = ValuationMath.SilverBullion(grams: 1000m, gramRate: 74.20m);
        var asScrap = Scrap(Karat.Silver999, grams: 1000m, payableFineness: 0.930m, gramRate: 74.20m);

        Assert.True(bar.Amount > asScrap.Amount);
        // The bar pays the full 74,20 a gram; hurda pays 69,01 (the milyem, rounded to the kuruş the
        // seller reads). Over a kilo that is 5.190 lira left on the counter.
        Assert.Equal(74.20m, bar.UnitPrice);
        Assert.Equal(69.01m, asScrap.UnitPrice);
        Assert.Equal(5190.00m, bar.Amount - asScrap.Amount);
    }

    [Fact]
    public void SilverBullion_CarriesNoGold()
    {
        // This method answers in money; what the bar counts for in has gümüş is FineValuation.Of, on the
        // shop's own board. A silver line that reported gold has grams would overstate the shop's gold
        // position by the whole silver drawer.
        Assert.Equal(0m, ValuationMath.SilverBullion(grams: 1000m, gramRate: 74.20m).PureGoldGrams);
    }

    [Theory]
    [InlineData(24, 7102.00)]
    [InlineData(22, 6890.00)]
    [InlineData(14, 4390.00)]
    public void Bullion_IsExactlyTheQuoteForItsOwnHallmark(int karat, decimal barGramRate)
    {
        // The whole reason bullion has its own method. GRAM_ALTIN/AYAR_22/AYAR_14 each already are
        // the price of a gram of bar at that exact hallmark — no fineness ratio between them, and none
        // of them read off the *has* rate the way the old path did.
        var result = ValuationMath.Bullion((Karat)karat, grams: 1m, barGramRate);

        Assert.Equal(barGramRate, result.UnitPrice);
        Assert.Equal(barGramRate, result.RateUsed);
    }

    [Fact]
    public void Bullion_At24Karat_BooksItsHallmark_995()
    {
        // 10 g × 0.995. The price comes off the bar's own GRAM_ALTIN quote and the metal off the
        // hallmark, and at 24K that hallmark is 995 for a bar and for scrap alike — see
        // KaratFineness.Karat24Fineness.
        var result = ValuationMath.Bullion(Karat.Karat24, grams: 10m, barGramRate: 7102.00m);

        Assert.Equal(9.950m, result.PureGoldGrams);
    }

    [Fact]
    public void Bullion_IsWorthMoreThanTheSameWeightOfScrap_AtTheSameHallmark()
    {
        // Same 22 karat, same gram, two different things. Scrap carries the shop's milyem — it has to
        // be assayed and melted; an assayed bar does not. Collapsing the two is what the split fixes.
        var bar = ValuationMath.Bullion(Karat.Karat22, grams: 1m, barGramRate: 7102.00m);
        var scrap = Scrap(Karat.Karat22, grams: 1m, payableFineness: 0.890m, gramRate: 7099.14m);

        Assert.True(bar.UnitPrice > scrap.UnitPrice);
    }

    [Fact]
    public void Unquoted_CarriesNoPriceAtAll_ButStillKnowsTheMetal()
    {
        // Zero used to stand for "no price", and the POS pre-filled it into the field — a çeyrek
        // handed over for nothing, with every figure downstream adding up.
        var result = ValuationResult.Unquoted(pureGoldGrams: CeyrekHas);

        Assert.Null(result.UnitPrice);
        Assert.Null(result.Amount);
        Assert.False(result.IsQuoted);
        Assert.Equal(CeyrekHas, result.PureGoldGrams);
    }
}
