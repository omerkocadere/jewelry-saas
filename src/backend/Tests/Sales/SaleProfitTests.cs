using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.ExchangeRates;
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

    /// <summary>A card slip charged <paramref name="charged"/>, at <paramref name="rate"/>.</summary>
    private static SaleDocumentTender CardChargedWith(
        decimal charged,
        decimal rate
    ) =>
        SaleDocumentTender.Take(
            TenderKind.CreditCard,
            ValuableRef.From(ValuableKind.Cash, SettlementUnit.TRY, null, null),
            LinePricing.Of(PriceBasis.PerUnit, quantity: charged, price: 1m),
            pureGoldGrams: 0m,
            costing: new TenderCosting(HasRate, charged),
            card: new SaleTenderCardTerms(1, rate)
        );

    // ── What a card actually settles ─────────────────────────────────────────

    /// <summary>
    /// ₺500 counted across the counter against a card, and ₺491 arrives.
    /// </summary>
    /// <remarks>
    /// <para><b>A fiş is settled by money the shop has, not by money it was promised.</b> The card was
    /// charged ₺500 and the bank will deposit ₺491, and the document used to close on the ₺500 — so a
    /// drawer that had paid out ₺500 in cash read as square while it was nine lira short, with the gap
    /// living only as a lira figure on a day summary. There is no ring in that transaction and so no
    /// margin for the fee to hide inside.</para>
    ///
    /// <para>Settled at what arrives, the same fiş is nine lira open and says so. The counter charges
    /// the difference, takes it in cash, or puts it on the customer's cari — all three are answers,
    /// and silence was not one of them.</para>
    /// </remarks>
    [Fact]
    public void ACardSettlesTheFisByWhatTheBankWillDeposit()
    {
        var card = CardChargedWith(500m, rate: 1.80m);

        Assert.Equal(500m, card.ChargedAmount);
        Assert.Equal(491m, card.NetAmount);

        // The figure the fiş balances against.
        Assert.Equal(491m, card.LineAmount);
    }

    /// <summary>
    /// The gap is not a gain on taking money, and costing it as one is the trap this pins.
    /// </summary>
    /// <remarks>
    /// A tender earns what it was taken below the shop's own standard for it. Money is worth its face,
    /// so the standard has to follow the figure that settles — left at the charge while the line moved
    /// to the deposit, the bank's ₺9 would arrive on the fiş as ₺9 of alım kârı.
    /// </remarks>
    [Fact]
    public void TheBanksCut_IsNotBookedAsAGainOnTakingMoney()
    {
        var card = CardChargedWith(500m, rate: 1.80m);

        Assert.Equal(491m, card.StandardAmount);
        Assert.Equal(0m, card.ProfitPureGoldGrams);
        Assert.Equal(0m, card.FinenessSurplusPureGold(HasRate));
    }

    [Fact]
    public void ACardTheCustomerCoveredArrivesWhole()
    {
        // Charged the fee on top, the bank deposits the agreed price and the fiş closes on it.
        var card = CardChargedWith(509.17m, rate: 1.80m);

        Assert.Equal(509.17m, card.ChargedAmount);
        Assert.Equal(500m, card.NetAmount);
        Assert.Equal(500m, card.LineAmount);
    }

    [Fact]
    public void ACardWithNoCommission_SettlesEveryLiraItWasCharged()
    {
        var card = CardChargedWith(500m, rate: 0m);

        Assert.Equal(500m, card.ChargedAmount);
        Assert.Equal(500m, card.LineAmount);
    }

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

    // ── The milyem kept but not earned ────────────────────────────────────────

    /// <summary>
    /// <b>A hurda holds more gold than the shop books it at, and that gap is not the fiş's profit.</b>
    ///
    /// <para>14 ayar comes in at 585 milyem and the shop's own buying rate is 570. Over 2,60 grams that
    /// is 1,521 has of metal against 1,482 booked — 0,039 the drawer is carrying and the fiş has not
    /// earned. It becomes profit the day the metal leaves; until then it covers the refinery and the
    /// assay risk, which is exactly why it is not counted twice.</para>
    /// </summary>
    [Fact]
    public void ScrapTakenIn_HoldsMoreGoldThanTheShopBookedItAt()
    {
        var scrap = SaleDocumentTender.Take(
            TenderKind.ScrapGold,
            ValuableRef.ScrapGold(Karat.Karat14),
            LinePricing.Of(PriceBasis.PerUnit, quantity: 2.60m, price: 3_846.15m),
            pureGoldGrams: PureMetal.GoldGrams(Karat.Karat14, 2.60m),
            costing: new TenderCosting(HasRate, 10_374m)
        );

        // 2,60 × 0,585 içinde, 10.374 ÷ 7.000 kitapta.
        Assert.Equal(1.521m, scrap.PureGoldGrams);
        Assert.Equal(0.039m, scrap.FinenessSurplusPureGold(HasRate));
    }

    /// <summary>Money is not metal: it has no hallmark to exceed its book value by.</summary>
    [Fact]
    public void Money_CarriesNoSurplus()
    {
        Assert.Equal(0m, CashOf(12_000m).FinenessSurplusPureGold(HasRate));
    }

    /// <summary>
    /// The fold carries it beside the profit and never inside it — the mixed fiş still earns 0,397.
    /// </summary>
    [Fact]
    public void TheSurplus_RidesBesideTheProfitRatherThanInsideIt()
    {
        var mixed = SaleProfitTotals.Of(
            HasRate,
            [RingSoldFor(12_000m)],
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

        Assert.Equal(0.039m, mixed.FinenessSurplus);

        // Untouched: the two figures answer different questions and neither may move the other.
        Assert.Equal(0.397m, mixed.TotalProfit);
    }

    /// <summary>No rate, no surplus — the same silence every other figure keeps.</summary>
    [Fact]
    public void WithNoRate_TheSurplusIsNotInventedEither()
    {
        var totals = SaleProfitTotals.Of(
            pureGoldRate: null,
            [SaleDocumentItem.ForProduct(TheRing, 12_000m, PureMetal.GoldOf(TheRing), LineCosting.None)],
            []
        );

        Assert.Equal(0m, totals.FinenessSurplus);
    }

    /// <summary>
    /// <b>The document keeps it, like every other headline figure.</b>
    ///
    /// <para>The profit report reads document columns and never joins to the lines — that is what
    /// makes a month's headline one grouped read. A surplus computable only from the tenders would
    /// have forced the first join into that query, and the first join is how a report starts timing
    /// out on the shop with the most sales.</para>
    /// </summary>
    [Fact]
    public void TheDocument_KeepsTheSurplusRatherThanLeavingItInTheLines()
    {
        var document = SaleDocument.Complete(
            documentNo: "FIS-2026-00001",
            storeId: 1,
            vaultId: 2,
            customerId: null,
            currency: DisplayCurrency.TRY,
            totals: new SaleTotals(12_000m, 12_000m, 1.170m, 1.521m),
            residual: LedgerResidual.InMoney(SettlementUnit.TRY, 0m),
            profit: SaleProfitTotals.Of(
                HasRate,
                [RingSoldFor(12_000m)],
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
            ),
            context: new SaleDocumentContext(
                OccurredAt: DateTimeOffset.UnixEpoch,
                SellerId: 1,
                SellerFullName: "Ömer Koçadere"
            ),
            notes: null
        );

        Assert.Equal(0.039m, document.FinenessSurplusPureGold);
        Assert.Equal(0.397m, document.TotalProfitPureGold);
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
        // A çeyrek the drawer cannot account for: it sells, it just cannot be scored. Left uncounted,
        // a fiş of five such lines would report a confident 0,000 profit.
        var unquoted = SaleDocumentItem.ForValuable(
            ValuableRef.Coin(3),
            LinePricing.Of(PriceBasis.PerUnit, quantity: 1m, price: 12_500m),
            pureGoldGrams: 1.606664m,
            LineCosting.FromVault(HasRate, unitCarryingCost: null, quantity: 1m)
        );

        var totals = SaleProfitTotals.Of(HasRate, [RingSoldFor(12_000m), unquoted], []);

        Assert.Equal(1, totals.UncostedLineCount);
        Assert.Equal(0.344m, totals.ItemProfit);
    }

    [Fact]
    public void ADrawerLineIsMeasuredAgainstWhatTheDrawerPaid()
    {
        // Two çeyrek the drawer holds at 1,550 has apiece, sold at 11.000 each. What the shop's own
        // board would have asked for them does not enter this: a gain is what a sale fetched over what
        // the metal cost, and a board is a plan.
        var coins = SaleDocumentItem.ForValuable(
            ValuableRef.Coin(3),
            LinePricing.Of(PriceBasis.PerUnit, quantity: 2m, price: 11_000m),
            pureGoldGrams: 3.213328m,
            LineCosting.FromVault(HasRate, unitCarryingCost: 1.550m, quantity: 2m)
        );

        Assert.Equal(22_000m, coins.LineTotal);

        // Held at 2 × 1,550 = 3,100; realised 22.000 ÷ 7.000 = 3,143.
        Assert.Equal(3.100m, coins.CostPureGoldGrams);
        Assert.Equal(3.143m, coins.RealizedPureGoldGrams);
        Assert.Equal(0.043m, coins.ProfitPureGoldGrams);

        // No target: the drawer bought this, it was never labelled.
        Assert.Null(coins.TargetPureGoldGrams);
    }

    [Fact]
    public void ADrawerLineWithNoCarryingValue_IsCountedRatherThanZeroed()
    {
        // The drawer holds metal the position cannot account for. Null, never zero: zero would report
        // the whole 22.000 ₺ as profit.
        var coins = SaleDocumentItem.ForValuable(
            ValuableRef.Coin(3),
            LinePricing.Of(PriceBasis.PerUnit, quantity: 2m, price: 11_000m),
            pureGoldGrams: 3.213328m,
            LineCosting.FromVault(HasRate, unitCarryingCost: null, quantity: 2m)
        );

        Assert.Null(coins.CostPureGoldGrams);
        Assert.Null(coins.ProfitPureGoldGrams);
        Assert.Equal(3.143m, coins.RealizedPureGoldGrams);

        Assert.Equal(1, SaleProfitTotals.Of(HasRate, [coins], []).UncostedLineCount);
    }

    // ── What the drawer's own money did ───────────────────────────────────────

    /// <summary>The lira a hurda alımı counts out, held at the rate the drawer took it in at.</summary>
    /// <remarks>
    /// This is the figure the shop owner's old system printed as <c>maliyet 6,99 has</c> beside a
    /// 50.000 ₺ payout, and the one this app used to leave at face value — which reported every payout
    /// as earning exactly nothing, on a line where the trade knows better.
    /// </remarks>
    private static SaleDocumentItem CashPaidOut(decimal amount, decimal? unitCarryingCost) =>
        SaleDocumentItem.ForValuable(
            ValuableRef.From(ValuableKind.Cash, SettlementUnit.TRY, null, null),
            LinePricing.Of(PriceBasis.PerUnit, quantity: amount, price: 1m),
            pureGoldGrams: 0m,
            LineCosting.FromVault(HasRate, unitCarryingCost, amount)
        );

    [Fact]
    public void CashPaidOutEarnsWhatTheRateDidWhileTheShopHeldIt()
    {
        // 50.000 ₺ that came in when has stood at 7.153 — 6,990 has, so 0,0001398 a lira — paid out on
        // a day has stands at 7.000. The shop's money bought more metal then than metal costs now.
        var cash = CashPaidOut(50_000m, unitCarryingCost: 0.0001398m);

        Assert.Equal(6.990m, cash.CostPureGoldGrams);
        Assert.Equal(7.143m, cash.RealizedPureGoldGrams);
        Assert.Equal(0.153m, cash.ProfitPureGoldGrams);

        // Money the drawer bought at no label, so nothing to fall short of.
        Assert.Null(cash.TargetPureGoldGrams);
    }

    [Fact]
    public void CashPaidOutAfterGoldRose_BooksALoss()
    {
        // The mirror, and the reason this line is worth booking at all: the same lira came in at 6.800
        // and buys less metal now. A shop that only ever booked the good direction would be reporting
        // half a position.
        var cash = CashPaidOut(50_000m, unitCarryingCost: 0.000147m);

        Assert.Equal(7.350m, cash.CostPureGoldGrams);
        Assert.Equal(7.143m, cash.RealizedPureGoldGrams);
        Assert.Equal(-0.207m, cash.ProfitPureGoldGrams);
    }

    // ── Against the labels ────────────────────────────────────────────────────

    [Fact]
    public void DrawerProfitIsExcludedFromTheTargetVariance()
    {
        // A labelled ring and an unlabelled payout on one fiş. The ring fell 0,067 short of its label;
        // the cash earned 0,153 on a rate that moved while the shop held it. The two must not cancel —
        // a variance that netted them would report a discounted ring as beating its price list.
        var totals = SaleProfitTotals.Of(
            HasRate,
            [RingSoldFor(12_000m), CashPaidOut(50_000m, unitCarryingCost: 0.0001398m)],
            []
        );

        Assert.Equal(0.153m, totals.DrawerProfit);
        Assert.Equal(0.497m, totals.ItemProfit);

        // The ring alone is measured against the ring's label: 0,344 made against 0,411 planned.
        Assert.Equal(-0.067m, totals.TargetVariance);
    }

    [Fact]
    public void TheThreeSourcesAddUpToTheTotal()
    {
        // The shop owner's three letters: AS off the shelf, what the drawer paid out, HG on metal
        // taken in. Nothing else earns, and nothing is counted twice.
        var scrap = SaleDocumentTender.Take(
            TenderKind.ScrapGold,
            ValuableRef.ScrapGold(Karat.Karat14),
            LinePricing.Of(PriceBasis.PerUnit, quantity: 2.60m, price: 3_846.15m),
            pureGoldGrams: PureMetal.GoldGrams(Karat.Karat14, 2.60m),
            costing: new TenderCosting(HasRate, 10_374m)
        );

        var totals = SaleProfitTotals.Of(
            HasRate,
            [RingSoldFor(12_000m), CashPaidOut(50_000m, unitCarryingCost: 0.0001398m)],
            [scrap]
        );

        var labelled = totals.ItemProfit - totals.DrawerProfit;

        Assert.Equal(0.344m, labelled);
        Assert.Equal(0.153m, totals.DrawerProfit);
        Assert.Equal(0.053m, totals.TenderProfit);
        Assert.Equal(labelled + totals.DrawerProfit + totals.TenderProfit, totals.TotalProfit);
    }

    [Fact]
    public void ADayOfOneSaleAndOnePurchase_IsMeasuredAgainstTheRingsLabelAlone()
    {
        // The hurda alımı pays out lira the drawer took in at today's own rate, so it earns nothing
        // and the day is the ring's story alone.
        var sale = SaleProfitTotals.Of(HasRate, [RingSoldFor(12_000m)], [CashOf(12_000m)]);
        var purchase = SaleProfitTotals.Of(HasRate, [CashPaidOut(60_000m, 8.571m / 60_000m)], []);

        Assert.Equal(0m, purchase.ItemProfit);

        // The report sums the sealed columns over the day and reads the gap once, exactly like this.
        var targetProfit = sale.Target + purchase.Target - (sale.Cost + purchase.Cost);
        var labelled = sale.ItemProfit - sale.DrawerProfit + purchase.ItemProfit - purchase.DrawerProfit;

        // The ring's own 0,411 — the cash paid out for the hurda has no label to fall short of.
        Assert.Equal(0.411m, targetProfit);
        Assert.Equal(-0.067m, labelled - targetProfit);
    }

    /// <summary>
    /// A rate and where it came from are one fact and travel as one. Handed to
    /// <c>SaleDocument.Complete</c> as two arguments they could be passed out of step — a fiş stamped
    /// <c>Feed</c> over a figure somebody typed — and nothing downstream could tell.
    /// </summary>
    [Fact]
    public void TheRateCarriesWhereItCameFrom()
    {
        var typed = SaleProfitTotals.Of(HasRate, [RingSoldFor(12_000m)], [], PureGoldRateSource.Entered);

        Assert.Equal(HasRate, typed.PureGoldRate);
        Assert.Equal(PureGoldRateSource.Entered, typed.RateSource);

        // No rate is no provenance either: there is nothing left for a source to be a fact about, and a
        // document reporting one would say the rate had an origin while showing no rate.
        var outage = SaleProfitTotals.Of(null, [RingSoldFor(12_000m)], [], PureGoldRateSource.Entered);

        Assert.Null(outage.PureGoldRate);
        Assert.Null(outage.RateSource);
    }
}
