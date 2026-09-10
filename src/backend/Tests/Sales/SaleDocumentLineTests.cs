using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Sales;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Tests.Sales;

/// <summary>
/// Pins the two line types — what leaves and what arrives.
/// </summary>
/// <remarks>
/// Both carry money the operator negotiated, and both take it as a resolved <see cref="LinePricing"/>
/// rather than as a quantity and a price to multiply — which is what keeps "bu partiye 10.000" on the
/// fiş as 10.000. The arithmetic itself is pinned in <c>LinePricingTests</c>.
/// </remarks>
public class SaleDocumentLineTests
{
    // ── Items ────────────────────────────────────────────────────────────────

    [Fact]
    public void AProductLine_SnapshotsTheProductAndCountsAsOnePiece()
    {
        var product = new Product
        {
            Id = 42,
            Code = "YZK-00123",
            ProductName = "Figaro Bileklik",
            Purity = Karat.Karat22,
            GrossWeight = 12.40m,
            NetWeight = 12.10m,
        };

        var item = SaleDocumentItem.ForProduct(product, unitPrice: 100_000m, pureGoldGrams: 11.08m, LineCosting.None);

        // Snapshotted, not joined: the fiş must still print March's weight after the product is
        // edited or trashed.
        Assert.Equal("YZK-00123", item.ProductCode);
        Assert.Equal(12.10m, item.NetWeight);

        // A Product row is one physical piece. There is no quantity to choose, and offering one would
        // let a fiş sell the same ring twice.
        Assert.Equal(1m, item.Quantity);
        Assert.Equal(100_000m, item.LineTotal);
        Assert.Null(item.Asset);
    }

    [Fact]
    public void AValuableLine_DerivesItsTotalFromTheNegotiatedUnitPrice()
    {
        // Two çeyrek out at an agreed 12.500 each.
        var item = SaleDocumentItem.ForValuable(
            ValuableRef.Coin(3),
            LinePricing.Of(PriceBasis.PerUnit, quantity: 2m, price: 12_500m),
            pureGoldGrams: 3.213328m,
            LineCosting.None
        );

        Assert.Equal(25_000m, item.LineTotal);
        Assert.Equal(ValuableKind.GoldCoin, item.Asset!.Kind);
        Assert.Null(item.ProductId);
    }

    [Fact]
    public void AValuableLine_RefusesAReferenceThatDescribesNothing()
    {
        // 22-karat dollars. No price, no fine weight, no place on a count sheet.
        var nonsense = ValuableRef.From(ValuableKind.Cash, SettlementUnit.TRY, Karat.Karat22, null);

        Assert.Throws<ArgumentException>(() => SaleDocumentItem.ForValuable(nonsense, LinePricing.Of(PriceBasis.PerUnit, 1m, 1m), 0m, LineCosting.None));
    }

    // ── Tenders ──────────────────────────────────────────────────────────────

    [Fact]
    public void AScrapTender_CarriesBothTheInstrumentAndTheSubstance()
    {
        // 34.55 g of 22K hurda taken at 868 a gram.
        var tender = SaleDocumentTender.Take(
            TenderKind.ScrapGold,
            ValuableRef.ScrapGold(Karat.Karat22),
            LinePricing.Of(PriceBasis.PerUnit, quantity: 34.55m, price: 868m),
            pureGoldGrams: 31.6478m,
            costing: TenderCosting.None,
            rateUsed: 6627.34m
        );

        Assert.Equal(TenderKind.ScrapGold, tender.TenderKind);
        Assert.Equal(ValuableKind.ScrapGold, tender.Kind);
        Assert.Equal(29_989.40m, tender.LineAmount);

        // No commission, so the shop keeps the line whole.
        Assert.Equal(tender.LineAmount, tender.NetAmount);
    }

    [Fact]
    public void ATenderWhoseSubstanceContradictsItsInstrument_IsRefused()
    {
        // A card made of scrap gold. It would get a drawer row nobody can count and a fine weight
        // that is not there.
        Assert.Throws<ArgumentException>(() =>
            SaleDocumentTender.Take(
                TenderKind.CreditCard,
                ValuableRef.ScrapGold(Karat.Karat22),
                LinePricing.Of(PriceBasis.PerUnit, 1m, 1m),
                0m,
                TenderCosting.None
            )
        );
    }

    [Fact]
    public void ATaksitliCard_DepositsWhatTheSheetLeavesAndTheFisFollowsIt()
    {
        // 25.000 over three instalments at 2,4% — the classic counter concession. The terminal is
        // given the 25.000 the seller typed and the bank keeps 600 of it, so the fiş is settled by
        // 24.400 and stands 600 open. Closed on the charge instead, the shop handed over 25.000 of
        // goods against 24.400 in the bank and every figure on the document read square.
        var tender = SaleDocumentTender.Take(
            TenderKind.CreditCard,
            ValuableRef.Cash(SettlementUnit.TRY),
            LinePricing.Of(PriceBasis.PerUnit, quantity: 25_000m, price: 1m),
            pureGoldGrams: 0m,
            costing: TenderCosting.None,
            card: new SaleTenderCardTerms(Instalments: 3, CommissionRate: 2.4m)
        );

        Assert.Equal(25_000m, tender.ChargedAmount);
        Assert.Equal(24_400m, tender.NetAmount);
        Assert.Equal(24_400m, tender.LineAmount);
        Assert.Equal(3, tender.Instalments);
    }

    [Fact]
    public void ForeignCash_IsPricedAtTheAgreedRateNotTheQuotedOne()
    {
        // "Sana doları 41'den alayım" — 1.000 USD at a negotiated 41, against a market 45.71.
        var tender = SaleDocumentTender.Take(
            TenderKind.Cash,
            ValuableRef.Cash(SettlementUnit.USD),
            LinePricing.Of(PriceBasis.PerUnit, quantity: 1_000m, price: 41m),
            pureGoldGrams: 0m,
            costing: TenderCosting.None,
            rateUsed: 45.71m
        );

        Assert.Equal(41_000m, tender.LineAmount);

        // The market rate is kept beside it, so the shop can see later what the concession cost.
        Assert.Equal(45.71m, tender.RateUsed);
    }

    // ── Card settlement ──────────────────────────────────────────────────────

    private static SaleDocumentTender Card(decimal charged, decimal? rate) =>
        SaleDocumentTender.Take(
            TenderKind.CreditCard,
            ValuableRef.From(ValuableKind.Cash, SettlementUnit.TRY, null, null),
            LinePricing.Of(PriceBasis.PerUnit, quantity: charged, price: 1m),
            pureGoldGrams: 0m,
            costing: TenderCosting.None,
            card: new SaleTenderCardTerms(1, rate),
            bankAccountId: 7
        );

    /// <summary>
    /// A ₺1.000 piece, a ₺1.000 slip, and ₺975 in the bank.
    /// </summary>
    /// <remarks>
    /// <para><b>The customer is ₺25 short and the fiş says so now.</b> It used to close on the ₺1.000
    /// the terminal was given, on the reasoning that the customer had paid in full and the cut was the
    /// shop's own cost. But the shop handed over a thousand lira of goods and has 975 — and on the fiş
    /// that started this, ₺500 of cash counted across the counter against a card, there is not even a
    /// margin for the difference to hide inside. The drawer was simply nine lira down and every figure
    /// on the document read square.</para>
    ///
    /// <para>Open by the difference, the counter has three answers: charge the terminal more, take the
    /// rest in cash, or put it on the customer's cari. Silence was not one of them.</para>
    /// </remarks>
    [Fact]
    public void ACardSettlesTheFisAtWhatTheBankDeposits()
    {
        var tender = Card(1_000m, 2.5m);

        Assert.Equal(1_000m, tender.ChargedAmount);
        Assert.Equal(975m, tender.NetAmount);
        Assert.Equal(975m, tender.LineAmount);
    }

    [Fact]
    public void ChargingTheTerminalMore_ClosesTheFisWhole()
    {
        // "Kartla ödersen şu kadar" — the seller keys the grossed-up figure and the deposit lands on
        // the goods price. Under `goods × (1 + rate)` it would land on 999,38, sixty-two kuruş short
        // every time, which is why the counter's own figure divides.
        var tender = Card(1_025.64m, 2.5m);

        Assert.Equal(1_025.64m, tender.ChargedAmount);
        Assert.Equal(1_000m, tender.NetAmount);
        Assert.Equal(1_000m, tender.LineAmount);
    }

    [Theory]
    [InlineData(1_000, 0.5)]
    [InlineData(1_000, 2.5)]
    [InlineData(4_500, 9)]
    [InlineData(137.40, 12.75)]
    [InlineData(99_999.99, 3.20)]
    public void TheThreeAmounts_ObeyOneEquation(decimal charged, decimal rate)
    {
        // Net = Charged × (1 − rate), and the line is the net. One equation and no branch: the arm
        // that divided existed only to keep a store-borne card settling at its charge.
        var tender = Card(charged, rate);
        var expected = Math.Round(charged * (1 - rate / 100m), 2, MidpointRounding.AwayFromZero);

        Assert.Equal(charged, tender.ChargedAmount);
        Assert.Equal(expected, tender.NetAmount);
        Assert.Equal(expected, tender.LineAmount);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(0d)]
    public void WithNoRate_TheWholeChargeArrives(double? rate)
    {
        var tender = Card(1_000m, rate is null ? null : (decimal)rate.Value);

        Assert.Equal(1_000m, tender.ChargedAmount);
        Assert.Equal(1_000m, tender.NetAmount);
        Assert.Equal(1_000m, tender.LineAmount);
    }

    [Fact]
    public void AHundredPercent_DepositsNothingRatherThanThrowing()
    {
        // The validator refuses this long before it arrives; the arithmetic still has to stay total,
        // and a rate that keeps everything leaves the fiş open by the whole slip.
        var tender = Card(1_000m, 100m);

        Assert.Equal(1_000m, tender.ChargedAmount);
        Assert.Equal(0m, tender.NetAmount);
        Assert.Equal(0m, tender.LineAmount);
    }


    [Fact]
    public void ANonCardTender_HasNothingBetweenTheThreeAmounts()
    {
        var cash = SaleDocumentTender.Take(
            TenderKind.Cash,
            ValuableRef.From(ValuableKind.Cash, SettlementUnit.TRY, null, null),
            LinePricing.Of(PriceBasis.PerUnit, quantity: 772m, price: 1m),
            pureGoldGrams: 0m,
            costing: TenderCosting.None
        );

        Assert.Equal(772m, cash.LineAmount);
        Assert.Equal(772m, cash.ChargedAmount);
        Assert.Equal(772m, cash.NetAmount);
    }
}
