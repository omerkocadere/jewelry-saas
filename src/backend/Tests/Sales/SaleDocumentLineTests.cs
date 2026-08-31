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
    public void ACardCommissionTheShopBears_ClosesTheFisAndCostsTheShop()
    {
        // 25.000 over three instalments at 2.4%, shop paying — the classic counter concession. The
        // terminal is given the 25.000 the seller typed, so the customer has paid in full and the fiş
        // closes; 600 of it stays with the bank, and that is the shop's margin, not a customer debt.
        var tender = SaleDocumentTender.Take(
            TenderKind.CreditCard,
            ValuableRef.Cash(SettlementUnit.TRY),
            LinePricing.Of(PriceBasis.PerUnit, quantity: 25_000m, price: 1m),
            pureGoldGrams: 0m,
            costing: TenderCosting.None,
            card: new SaleTenderCardTerms(Instalments: 3, CommissionRate: 2.4m, Bearer: CommissionBearer.Store)
        );

        Assert.Equal(25_000m, tender.ChargedAmount);
        Assert.Equal(25_000m, tender.LineAmount);
        Assert.Equal(24_400m, tender.NetAmount);
        Assert.Equal(3, tender.Instalments);
    }

    [Fact]
    public void ACardCommissionTheCustomerBears_LeavesTheLineWhole()
    {
        // The trap. When the customer pays the commission the card was charged more to begin with, so
        // deducting here would take the same 2.4% twice and understate the day's takings.
        var tender = SaleDocumentTender.Take(
            TenderKind.CreditCard,
            ValuableRef.Cash(SettlementUnit.TRY),
            LinePricing.Of(PriceBasis.PerUnit, quantity: 25_000m, price: 1m),
            pureGoldGrams: 0m,
            costing: TenderCosting.None,
            card: new SaleTenderCardTerms(3, 2.4m, CommissionBearer.Customer)
        );

        Assert.Equal(25_000m, tender.NetAmount);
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

    private static SaleDocumentTender Card(decimal amount, decimal? rate, CommissionBearer? bearer) =>
        SaleDocumentTender.Take(
            TenderKind.CreditCard,
            ValuableRef.From(ValuableKind.Cash, SettlementUnit.TRY, null, null),
            LinePricing.Of(PriceBasis.PerUnit, quantity: amount, price: 1m),
            pureGoldGrams: 0m,
            costing: TenderCosting.None,
            card: new SaleTenderCardTerms(1, rate, bearer),
            bankAccountId: 7
        );

    [Fact]
    public void AStoreBorneCard_ChargesTheGoodsPriceAndLeavesTheShopShort()
    {
        // "Mağaza öder": the customer's card is charged the face amount and the 25 the bank keeps is
        // the shop's own cost. The fiş still closes at 1.000, because that is what the customer paid.
        var tender = Card(1_000m, 2.5m, CommissionBearer.Store);

        Assert.Equal(1_000m, tender.ChargedAmount);
        Assert.Equal(1_000m, tender.LineAmount);
        Assert.Equal(975m, tender.NetAmount);
    }

    [Fact]
    public void ACustomerBorneCard_ChargesMoreAndLeavesTheShopWhole()
    {
        var tender = Card(1_000m, 2.5m, CommissionBearer.Customer);

        Assert.Equal(1_025.64m, tender.ChargedAmount);
        Assert.Equal(1_000m, tender.LineAmount);
        Assert.Equal(1_000m, tender.NetAmount);
    }

    [Theory]
    [InlineData(1_000, 2.5)]
    [InlineData(4_500, 9)]
    [InlineData(99_999.99, 3.20)]
    public void EveryCard_SettlesTheFisAtWhatTheSellerTyped(decimal amount, decimal rate)
    {
        // The rule that replaced two: the seller types what the goods came to, and that is what the
        // fiş closes on, whoever bears the fee. Settling a store-borne card at the net instead put the
        // bank's cut on the customer's cari as a debt they had not incurred — and refused the sale
        // outright when there was no customer to carry it, which is most card sales at a counter.
        foreach (var bearer in new[] { CommissionBearer.Store, CommissionBearer.Customer })
        {
            var tender = Card(amount, rate, bearer);

            Assert.Equal(amount, tender.LineAmount);
        }
    }

    [Fact]
    public void AStoreBorneCard_ShowsItsCostAsTheGapBetweenChargedAndNet()
    {
        // The concession has to be visible somewhere, and this is where: not as a shortfall on the
        // fiş, which would name the customer as owing it, but as the shop's own margin loss — which
        // is what `GetSalesSummaryQuery` sums into CommissionBorne.
        var tender = Card(1_000m, 2.5m, CommissionBearer.Store);

        Assert.Equal(25m, tender.ChargedAmount - tender.NetAmount);
    }

    [Fact]
    public void ACustomerBorneCard_CostsTheShopNothing()
    {
        // The sentence "the customer is paying the commission" is only true if this holds. Under
        // `goods × (1 + rate)` the shop would land on 999,38 — 62 kuruş short, every time.
        var tender = Card(1_000m, 2.5m, CommissionBearer.Customer);

        Assert.Equal(tender.LineAmount, tender.NetAmount);
        Assert.NotEqual(1_025m, tender.ChargedAmount);
    }

    [Theory]
    [InlineData(1_000, 0.5)]
    [InlineData(1_000, 2.5)]
    [InlineData(4_500, 9)]
    [InlineData(137.40, 12.75)]
    [InlineData(99_999.99, 3.20)]
    public void TheThreeAmounts_ObeyOneEquation(decimal amount, decimal rate)
    {
        // Net = Charged × (1 − rate), whoever bears it. This is the invariant the whole card path
        // rests on, and the reason grossing up divides rather than multiplying: `line × (1 + rate)`
        // satisfies it for neither bearer.
        foreach (var bearer in new[] { CommissionBearer.Store, CommissionBearer.Customer })
        {
            var tender = Card(amount, rate, bearer);
            var expected = Math.Round(tender.ChargedAmount * (1 - rate / 100m), 2, MidpointRounding.AwayFromZero);

            Assert.Equal(expected, tender.NetAmount);
        }
    }

    [Theory]
    [InlineData(null, CommissionBearer.Store)]
    [InlineData(0d, CommissionBearer.Store)]
    [InlineData(2.5, null)]
    public void WithoutBothHalvesOfTheTerms_NothingIsTaken(double? rate, CommissionBearer? bearer)
    {
        // A rate with nobody bearing it says nothing about what the shop received, and a bearer with
        // no rate is a decision about zero. Either way the line stands as it is.
        var tender = Card(1_000m, rate is null ? null : (decimal)rate.Value, bearer);

        Assert.Equal(1_000m, tender.ChargedAmount);
        Assert.Equal(1_000m, tender.NetAmount);
    }

    [Fact]
    public void ACustomerBorneHundredPercent_FallsThroughRatherThanDividingByZero()
    {
        // No charge is large enough to leave the shop the line. The validator refuses this long
        // before it arrives; the arithmetic still has to stay total.
        var tender = Card(1_000m, 100m, CommissionBearer.Customer);

        Assert.Equal(1_000m, tender.ChargedAmount);
        Assert.Equal(1_000m, tender.NetAmount);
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
