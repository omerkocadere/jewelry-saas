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
    /// the maths.</b> That is the composition under test: <see cref="ValuationMath.Scrap"/> used to
    /// derive the figure itself from the purity, which converted a 925 mark just as readily as a 916
    /// one and reported silver's weight in a field named <c>PureGoldGrams</c>. Pinning the pair here
    /// means a future signature change cannot quietly reintroduce it.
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

    [Fact]
    public void Scrap_PricesSilverOffTheSilverRate()
    {
        // The caller passes whichever metal's gram rate applies; the maths does not care which.
        var result = Scrap(Karat.Silver925, grams: 100m, payableFineness: 0.900m, gramRate: 40m);

        Assert.Equal(3600m, result.Amount);
    }

    [Fact]
    public void Scrap_Silver_CarriesNoGold()
    {
        // 100 g of 925 is 92.5 g of fine SILVER. Booked as gold — which is what happened while the
        // maths derived the figure from the hallmark — every silver purchase grew the shop's has
        // position, and the fiş, the sale list and SalesSummaryDto.PureGoldOut all agreed on a number
        // no metal backed. The silver figure is the drawer's own, from PureMetal.SilverOf.
        var result = Scrap(Karat.Silver925, grams: 100m, payableFineness: 0.900m, gramRate: 40m);

        Assert.Equal(0m, result.PureGoldGrams);
    }

    [Fact]
    public void Scrap_Silver_BooksTheSameGoldWithOrWithoutAQuote()
    {
        // The two halves of ValueScrapAsync: an unquoted line hands back PureMetal's figure directly,
        // a quoted one hands it to the maths. Both must be the same, or a request answers differently
        // depending on whether the rate feed happened to be up when it arrived.
        var quoted = Scrap(Karat.Silver925, grams: 100m, payableFineness: 0.900m, gramRate: 40m);
        var unquoted = ValuationResult.Unquoted(PureMetal.GoldGrams(Karat.Silver925, 100m));

        Assert.Equal(unquoted.PureGoldGrams, quoted.PureGoldGrams);
    }

    /// <summary>The provider's bid for an eski çeyrek in the 2026-05-22 capture.</summary>
    private const decimal CeyrekQuote = 10_690m;

    /// <summary>Fine gold in one çeyrek — 1.7540 g at 916‰. Physics, not price.</summary>
    private const decimal CeyrekPureGrams = 1.606664m;

    [Fact]
    public void Coin_WithNoMargin_PricesAtExactlyWhatTheMarketQuotes()
    {
        // A shop that has set nothing charges what the market charges. Honest, and never accidentally
        // at a loss — the same reasoning as the hallmark fallback on scrap.
        var result = ValuationMath.Coin(CeyrekPureGrams, 1m, CeyrekQuote, marginPercent: 0m, ValuationSide.Sell);

        Assert.Equal(CeyrekQuote, result.UnitPrice);
    }

    [Fact]
    public void Coin_IsNotPricedFromTheGoldInIt()
    {
        // The whole point of the rewrite. At 4000/g the çeyrek's melt is 6,426.66 — the market says
        // 10,690, and deriving the price from the weight is what put the gremse 3% off.
        var result = ValuationMath.Coin(CeyrekPureGrams, 1m, CeyrekQuote, 0m, ValuationSide.Sell);

        Assert.NotEqual(Math.Round(CeyrekPureGrams * GramRate, 2), result.UnitPrice);
        Assert.Equal(CeyrekQuote, result.UnitPrice);
    }

    [Fact]
    public void Coin_Buying_TakesTheMarginOffTheQuote()
    {
        // The shop pays under the provider's bid. 10,690 less 1% is 10,583.10.
        var result = ValuationMath.Coin(CeyrekPureGrams, 1m, CeyrekQuote, marginPercent: 1m, ValuationSide.Buy);

        Assert.Equal(10_583.10m, result.UnitPrice);
    }

    [Fact]
    public void Coin_Selling_AddsTheMarginToTheQuote()
    {
        // And charges over the ask. 10,690 plus 2% is 10,903.80.
        var result = ValuationMath.Coin(CeyrekPureGrams, 1m, CeyrekQuote, marginPercent: 2m, ValuationSide.Sell);

        Assert.Equal(10_903.80m, result.UnitPrice);
    }

    [Fact]
    public void Coin_TheSameMargin_WidensTheSpreadOnBothSides()
    {
        // One non-negative number per side, each widening outward. A sign would be a second and
        // contradictory answer to a question the column name already settles.
        var buy = ValuationMath.Coin(CeyrekPureGrams, 1m, CeyrekQuote, 1.5m, ValuationSide.Buy);
        var sell = ValuationMath.Coin(CeyrekPureGrams, 1m, CeyrekQuote, 1.5m, ValuationSide.Sell);

        Assert.True(buy.UnitPrice < CeyrekQuote);
        Assert.True(sell.UnitPrice > CeyrekQuote);
    }

    [Fact]
    public void Coin_MultipliesByTheCount()
    {
        // The two çeyrek the customer handed over in the Nasip call.
        var one = ValuationMath.Coin(CeyrekPureGrams, 1m, CeyrekQuote, 3m, ValuationSide.Sell);
        var two = ValuationMath.Coin(CeyrekPureGrams, 2m, CeyrekQuote, 3m, ValuationSide.Sell);

        Assert.Equal(one.UnitPrice, two.UnitPrice);
        Assert.Equal(one.Amount * 2, two.Amount);
        Assert.Equal(CeyrekPureGrams * 2, two.PureGoldGrams);
    }

    [Fact]
    public void Coin_BooksTheFineGoldItActuallyHolds_WhateverThePrice()
    {
        // Price and metal move independently. The margin is money; it never becomes gold in a drawer.
        var cheap = ValuationMath.Coin(CeyrekPureGrams, 5m, CeyrekQuote, 0m, ValuationSide.Buy);
        var dear = ValuationMath.Coin(CeyrekPureGrams, 5m, CeyrekQuote, 12m, ValuationSide.Sell);

        Assert.Equal(CeyrekPureGrams * 5, cheap.PureGoldGrams);
        Assert.Equal(cheap.PureGoldGrams, dear.PureGoldGrams);
    }

    [Fact]
    public void Coin_RecordsTheQuoteItWasPricedOff()
    {
        // Not the gram gold rate: that number took no part in this price, and naming it would send a
        // reader looking for arithmetic that never happened.
        var result = ValuationMath.Coin(CeyrekPureGrams, 1m, CeyrekQuote, 2m, ValuationSide.Sell);

        Assert.Equal(CeyrekQuote, result.RateUsed);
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
        // The fine-silver figure is the drawer's own — PureMetal.SilverOf. A silver line that
        // reported has grams would overstate the shop's gold position by the whole silver drawer.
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
        var result = ValuationResult.Unquoted(pureGoldGrams: 1.606664m);

        Assert.Null(result.UnitPrice);
        Assert.Null(result.Amount);
        Assert.False(result.IsQuoted);
        Assert.Equal(1.606664m, result.PureGoldGrams);
    }
}
