using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Sales;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Tests.Sales;

/// <summary>
/// What a fiş actually earned, in has — the shop owner's two scenarios, pinned end to end.
/// </summary>
/// <remarks>
/// <para>The piece throughout is the one the requirement was written around: <b>14 ayar, 2,00 gr net,
/// 100 milyem işçilik, %30 hedef kâr</b>, with has at <b>7.000 ₺</b>. Its cost is 1,370 has and its
/// label is 1,781 — figures a jeweler checks by hand, which is why they are written out rather than
/// computed in the test.</para>
///
/// <para><b>The two scenarios differ only in how the same sale was paid for, and that is the point.</b>
/// Twelve thousand lira in cash, or two thousand plus a hurda: the ring earns 0,344 has either way. A
/// tender that takes a position of its own — metal, foreign currency — earns its own figure beside it,
/// and never by moving the first one.</para>
/// </remarks>
public class SaleProfitTests
{
    private const decimal HasRate = 7_000m;

    /// <summary>14 ayar, 2,00 gr, 100 milyem işçilik, %30.</summary>
    private static Product TheRing =>
        new()
        {
            Id = 1,
            Code = "YZK-00001",
            ProductName = "14 Ayar Altın Yüzük",
            PricingMode = PricingMode.GramBased,
            MetalType = MetalType.Gold,
            Purity = Karat.Karat14,
            GrossWeight = 2.00m,
            NetWeight = 2.00m,
            Workmanship = 0.100m,
            ProfitMargin = 30.00m,
        };

    /// <summary>The ring, sold for <paramref name="price"/>, costed the way the handler costs it.</summary>
    private static SaleDocumentItem RingSoldFor(decimal price)
    {
        var cost = ProductCost.PureGoldOf(TheRing);

        return SaleDocumentItem.ForProduct(
            TheRing,
            unitPrice: price,
            pureGoldGrams: PureMetal.GoldOf(TheRing),
            new LineCosting(HasRate, cost, ProductCost.TargetPureGoldOf(cost, TheRing.ProfitMargin))
        );
    }

    private static SaleDocumentTender CashOf(decimal amount) =>
        SaleDocumentTender.Take(
            TenderKind.Cash,
            ValuableRef.From(ValuableKind.Cash, SettlementUnit.TRY, null, null),
            LinePricing.Of(PriceBasis.PerUnit, quantity: amount, price: 1m),
            pureGoldGrams: 0m,
            // Money in the document's own currency is worth its face. ValuationService answers exactly
            // this — Cash(amount, rate: 1) — so the tender settles the fiş and earns nothing.
            costing: new TenderCosting(HasRate, amount)
        );

    // ── The piece ─────────────────────────────────────────────────────────────

    [Fact]
    public void TheLabelFigures_AreTheOnesTheShopOwnerWroteDown()
    {
        var item = RingSoldFor(12_000m);

        Assert.Equal(1.370m, item.CostPureGoldGrams);
        Assert.Equal(1.781m, item.TargetPureGoldGrams);

        // Hedef kâr is the gap, never a third stored column.
        Assert.Equal(0.411m, item.TargetPureGoldGrams - item.CostPureGoldGrams);
    }

    // ── Senaryo 1: the whole 12.000 in cash ───────────────────────────────────

    [Fact]
    public void ARingSoldUnderItsLabel_StillTurnsAProfit()
    {
        var item = RingSoldFor(12_000m);

        // 12.000 ÷ 7.000. The fiş fell 0,067 has short of its target and is still 0,344 ahead of cost —
        // the distinction the whole feature exists to draw.
        Assert.Equal(1.714m, item.RealizedPureGoldGrams);
        Assert.Equal(0.344m, item.ProfitPureGoldGrams);
    }

    [Fact]
    public void CashSettlesTheFisAndEarnsNothing()
    {
        var cash = CashOf(12_000m);

        Assert.Equal(0m, cash.ProfitPureGoldGrams);

        // Sealed all the same: what the 12.000 was worth in metal the moment it came in. Whatever the
        // shop later makes or loses on that cash is a separate story and must not restate this sale.
        Assert.Equal(1.714m, cash.PureGoldValue);
    }

    [Fact]
    public void AllCashFis_EarnsExactlyWhatTheRingEarned()
    {
        var totals = SaleProfitTotals.Of(HasRate, [RingSoldFor(12_000m)], [CashOf(12_000m)]);

        Assert.Equal(1.370m, totals.Cost);
        Assert.Equal(1.781m, totals.Target);
        Assert.Equal(1.714m, totals.Realized);
        Assert.Equal(0.344m, totals.ItemProfit);
        Assert.Equal(0m, totals.TenderProfit);
        Assert.Equal(0.344m, totals.TotalProfit);
        Assert.Equal(0, totals.UncostedLineCount);
    }

    // ── Senaryo 2: 2.000 cash + 2,60 gr hurda ─────────────────────────────────

    /// <summary>
    /// The standard value the counter shows before anyone negotiates: 2,60 gr of 14 ayar hurda at the
    /// shop's own 570 milyem, at 7.000 the gram.
    /// </summary>
    [Fact]
    public void TheStandardScrapValue_IsTheShopsOwnMilyemTimesTheRate()
    {
        var quoted = ValuationMath.Scrap(
            grams: 2.60m,
            payableFineness: 0.570m,
            gramRate: HasRate,
            pureGoldGrams: PureMetal.GoldGrams(Karat.Karat14, 2.60m)
        );

        // "Bu hurdanın standart alış değeri: 10.374,00 ₺" — the figure the seller reads and argues from.
        Assert.Equal(10_374m, quoted.Amount);
    }

    [Fact]
    public void ScrapTakenBelowTheShopsOwnMilyem_EarnsItsOwnProfit()
    {
        // The seller agrees "hurdayı 10.000'e sayalım". What they actually type is a gram price, so the
        // line lands a kuruş under the round number — 3.846,15 × 2,60 = 9.999,99. That is the counter,
        // not a rounding bug, and the gain is unaffected at three decimals.
        var scrap = SaleDocumentTender.Take(
            TenderKind.ScrapGold,
            ValuableRef.ScrapGold(Karat.Karat14),
            LinePricing.Of(PriceBasis.PerUnit, quantity: 2.60m, price: 3_846.15m),
            pureGoldGrams: PureMetal.GoldGrams(Karat.Karat14, 2.60m),
            costing: new TenderCosting(HasRate, 10_374m)
        );

        Assert.Equal(9_999.99m, scrap.LineAmount);
        Assert.Equal(10_374m, scrap.StandardAmount);

        // 374,01 ÷ 7.000. A second, independent source of profit on the same fiş.
        Assert.Equal(0.053m, scrap.ProfitPureGoldGrams);
    }

    [Fact]
    public void HowItWasPaidDoesNotMoveWhatTheSaleEarned()
    {
        var ring = RingSoldFor(12_000m);

        var mixed = SaleProfitTotals.Of(
            HasRate,
            [ring],
            [
                CashOf(2_000m),
                SaleDocumentTender.Take(
                    TenderKind.ScrapGold,
                    ValuableRef.ScrapGold(Karat.Karat14),
                    LinePricing.Of(PriceBasis.PerUnit, quantity: 2.60m, price: 3_846.15m),
                    pureGoldGrams: PureMetal.GoldGrams(Karat.Karat14, 2.60m),
                    costing: new TenderCosting(HasRate, 10_374m)
                ),
            ]
        );

        // Identical to the all-cash fiş. The ring's profit is a fact about the ring.
        Assert.Equal(0.344m, mixed.ItemProfit);

        // And the hurda's gain rides beside it rather than inside it.
        Assert.Equal(0.053m, mixed.TenderProfit);
        Assert.Equal(0.397m, mixed.TotalProfit);
    }

    // ── When the feed is down ─────────────────────────────────────────────────

    [Fact]
    public void WithNoRate_NothingIsSealedAndNothingIsInvented()
    {
        var item = SaleDocumentItem.ForProduct(TheRing, 12_000m, PureMetal.GoldOf(TheRing), LineCosting.None);

        Assert.Null(item.RealizedPureGoldGrams);
        Assert.Null(item.ProfitPureGoldGrams);

        // The line total is untouched: a price two parties agreed does not depend on a feed.
        Assert.Equal(12_000m, item.LineTotal);
    }

    [Fact]
    public void WithNoRate_TheFoldIsEmptyRatherThanZeroed()
    {
        var totals = SaleProfitTotals.Of(
            pureGoldRate: null,
            [SaleDocumentItem.ForProduct(TheRing, 12_000m, PureMetal.GoldOf(TheRing), LineCosting.None)],
            []
        );

        // Null rather than 0 is what lets the screen say "kâr hesaplanamadı" instead of "kâr: 0,000",
        // which reads as a sale that made nothing.
        Assert.Null(totals.PureGoldRate);
        Assert.Equal(0m, totals.TotalProfit);
    }

    [Fact]
    public void AnUnquotedLine_IsCountedRatherThanSilentlyDropped()
    {
        // A çeyrek nobody quotes today: it sells, it just cannot be scored. Left uncounted, a fiş of
        // five such lines would report a confident 0,000 profit.
        var unquoted = SaleDocumentItem.ForValuable(
            ValuableRef.Coin(3),
            LinePricing.Of(PriceBasis.PerUnit, quantity: 1m, price: 12_500m),
            pureGoldGrams: 1.606664m,
            LineCosting.FromStandard(HasRate, standardAmount: null)
        );

        var totals = SaleProfitTotals.Of(HasRate, [RingSoldFor(12_000m), unquoted], []);

        Assert.Equal(1, totals.UncostedLineCount);
        Assert.Equal(0.344m, totals.ItemProfit);
    }

    [Fact]
    public void ADrawerLineSoldAboveTheShopsOwnQuote_EarnsTheDifference()
    {
        // Two çeyrek the shop would have asked 10.900 each for, sold at 11.000. The same rule as the
        // hurda, on the other side of the counter.
        var coins = SaleDocumentItem.ForValuable(
            ValuableRef.Coin(3),
            LinePricing.Of(PriceBasis.PerUnit, quantity: 2m, price: 11_000m),
            pureGoldGrams: 3.213328m,
            LineCosting.FromStandard(HasRate, standardAmount: 21_800m)
        );

        Assert.Equal(22_000m, coins.LineTotal);

        // Basis 21.800 ÷ 7.000 = 3,114; realised 22.000 ÷ 7.000 = 3,143.
        Assert.Equal(3.114m, coins.CostPureGoldGrams);
        Assert.Equal(3.143m, coins.RealizedPureGoldGrams);
        Assert.Equal(0.029m, coins.ProfitPureGoldGrams);

        // No target: the quote it was priced against already is one.
        Assert.Null(coins.TargetPureGoldGrams);
    }

    // ── Against the labels ────────────────────────────────────────────────────

    /// <summary>The 60.000 ₺ a hurda alımı pays out: a line that is worth its face and plans no margin.</summary>
    private static SaleDocumentItem CashPaidOut(decimal amount) =>
        SaleDocumentItem.ForValuable(
            ValuableRef.From(ValuableKind.Cash, SettlementUnit.TRY, null, null),
            LinePricing.Of(PriceBasis.PerUnit, quantity: amount, price: 1m),
            pureGoldGrams: 0m,
            LineCosting.FromStandard(HasRate, standardAmount: amount)
        );

    [Fact]
    public void CashPaidOutForScrap_IsMeantToFetchExactlyWhatItCost()
    {
        var cash = CashPaidOut(60_000m);

        // 60.000 ÷ 7.000, costed and realised alike; no label, so no target of its own.
        Assert.Equal(8.571m, cash.CostPureGoldGrams);
        Assert.Equal(8.571m, cash.RealizedPureGoldGrams);
        Assert.Null(cash.TargetPureGoldGrams);

        var totals = SaleProfitTotals.Of(HasRate, [cash], []);

        // The fold reads the quote as the target, so the two columns cover the same lines and the gap
        // between them is what the labels planned — nothing, here. Summing Target over labelled lines
        // alone left this 8,571 in Cost and out of Target, and the day read as 8,4 has ahead of a price
        // list nobody had beaten.
        Assert.Equal(totals.Cost, totals.Target);
        Assert.Equal(0m, totals.TargetVariance);
    }

    [Fact]
    public void ADrawerLineSoldAboveItsQuote_IsThatMuchAheadOfTheLabels()
    {
        var coins = SaleDocumentItem.ForValuable(
            ValuableRef.Coin(3),
            LinePricing.Of(PriceBasis.PerUnit, quantity: 2m, price: 11_000m),
            pureGoldGrams: 3.213328m,
            LineCosting.FromStandard(HasRate, standardAmount: 21_800m)
        );

        var totals = SaleProfitTotals.Of(HasRate, [coins], []);

        // The quote was the label. 22.000 against 21.800 is 0,029 over it, and the variance says so.
        Assert.Equal(0.029m, totals.TargetVariance);
    }

    [Fact]
    public void ADayOfOneSaleAndOnePurchase_IsMeasuredAgainstTheRingsLabelAlone()
    {
        var sale = SaleProfitTotals.Of(HasRate, [RingSoldFor(12_000m)], [CashOf(12_000m)]);
        var purchase = SaleProfitTotals.Of(HasRate, [CashPaidOut(60_000m)], []);

        // The report sums the sealed columns over the day and reads the gap once, exactly like this.
        var targetProfit = sale.Target + purchase.Target - (sale.Cost + purchase.Cost);

        // The ring's own 0,411 — the cash paid out for the hurda has no label to fall short of.
        Assert.Equal(0.411m, targetProfit);
        Assert.Equal(-0.067m, sale.ItemProfit + purchase.ItemProfit - targetProfit);
    }
}
