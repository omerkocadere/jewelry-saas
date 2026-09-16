using KuyumSmart.Domain.Common;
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
    /// <summary>
    /// A register that measures nothing in has — what these money-only pins need, since what a line is
    /// worth in metal is <c>SaleProfitTests</c>' business.
    /// </summary>
    private static readonly FineSettlement NoHas = new(
        null,
        new ValuationBoard
        {
            GoldRates = new Dictionary<DisplayCurrency, FineRate>(),
            SilverRates = new Dictionary<DisplayCurrency, FineRate>(),
            ScrapPureFineness = new Dictionary<Karat, decimal>(),
            CoinPureGold = new Dictionary<int, decimal>(),
        }
    );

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

        var item = SaleDocumentItem.ForProduct(product, unitPrice: 100_000m, pureGoldGrams: 11.08m, LegValuation.Unvalued);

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
    public void AFixedCostLine_SnapshotsTheCostAndCarriesNoHas()
    {
        var watch = new Product
        {
            Id = 43,
            Code = "SAT-00001",
            ProductName = "Kol Saati",
            PricingMode = PricingMode.FixedCost,
            FixedCostInfo = new FixedCostInfo(6_000m, DisplayCurrency.TRY),
        };

        var item = SaleDocumentItem.ForFixedCostProduct(watch, 9_500m, DisplayCurrency.TRY, new Dictionary<DisplayCurrency, decimal?>());

        // The card may be edited tomorrow; what this sale cost the shop may not.
        Assert.Equal(6_000m, item.CostAmount);
        Assert.Equal(DisplayCurrency.TRY, item.CostCurrency);
        Assert.Equal(3_500m, item.Profit);
        Assert.Equal(0m, item.PureGoldGrams);
        Assert.Null(item.FineValue);
    }

    [Fact]
    public void AValuableLine_DerivesItsTotalFromTheNegotiatedUnitPrice()
    {
        // Two çeyrek out at an agreed 12.500 each.
        var item = SaleDocumentItem.ForValuable(
            ValuableRef.Coin(3),
            LinePricing.Of(PriceBasis.PerUnit, quantity: 2m, price: 12_500m),
            pureGoldGrams: 3.213328m,
            LegValuation.Unvalued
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

        Assert.Throws<ArgumentException>(() => SaleDocumentItem.ForValuable(nonsense, LinePricing.Of(PriceBasis.PerUnit, 1m, 1m), 0m, LegValuation.Unvalued));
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
            settlement: NoHas,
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
                NoHas
            )
        );
    }

    [Fact]
    public void ACardCommissionTheShopBears_LeavesTheFisOpenByTheCut()
    {
        // 25.000 over three instalments at 2,4%, the shop's own POS. The terminal is given the 25.000
        // the seller typed and the bank keeps 600 of it, so 24.400 arrives and the fiş stands 600
        // open — which the counter then takes in cash. The slip may not carry it: adding a commission
        // to what the cardholder is charged is what 5464/17 forbids.
        var tender = SaleDocumentTender.Take(
            TenderKind.CreditCard,
            ValuableRef.Cash(SettlementUnit.TRY),
            LinePricing.Of(PriceBasis.PerUnit, quantity: 25_000m, price: 1m),
            pureGoldGrams: 0m,
            settlement: NoHas,
            card: new SaleTenderCardTerms(Instalments: 3, CommissionRate: 2.4m, Bearer: CommissionBearer.Store)
        );

        Assert.Equal(25_000m, tender.ChargedAmount);
        Assert.Equal(24_400m, tender.NetAmount);
        Assert.Equal(24_400m, tender.LineAmount);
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
            settlement: NoHas,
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
            settlement: NoHas,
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
            settlement: NoHas,
            card: new SaleTenderCardTerms(1, rate, bearer),
            bankAccountId: 7
        );

    [Fact]
    public void AStoreBorneCard_ChargesTheGoodsPriceAndLeavesTheFisShort()
    {
        // "Mağaza öder": the terminal is given the goods price, the bank keeps 25, and the shop banks
        // 975. The fiş is 25 open and says so — the shop handed over a thousand lira of goods and has
        // nine hundred and seventy-five, and there is no reading of that where it is square.
        var tender = Card(1_000m, 2.5m, CommissionBearer.Store);

        Assert.Equal(1_000m, tender.ChargedAmount);
        Assert.Equal(975m, tender.NetAmount);
        Assert.Equal(975m, tender.LineAmount);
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
    public void EveryCard_SettlesTheFisAtWhatTheBankDeposits(decimal amount, decimal rate)
    {
        // One rule for both bearers, and it is the deposit. The seller types the goods price either
        // way; what the bearer decides is what the terminal is given. Customer-borne, it is given more
        // and the deposit lands on the typed figure, so the fiş closes. Store-borne, it is given the
        // typed figure and the deposit is short by the cut, so the fiş stays open by it.
        foreach (var bearer in new[] { CommissionBearer.Store, CommissionBearer.Customer })
        {
            var tender = Card(amount, rate, bearer);

            Assert.Equal(tender.NetAmount, tender.LineAmount);
        }

        Assert.Equal(amount, Card(amount, rate, CommissionBearer.Customer).LineAmount);
    }

    [Fact]
    public void AStoreBorneCard_ShowsTheCutAsTheGapBetweenChargedAndNet()
    {
        // The cut has to be readable somewhere, and this is where: what the POS statement will say
        // against what the bank deposited. The same subtraction is the shortfall the fiş now carries,
        // so the counter and the statement name one figure rather than two.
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
            settlement: NoHas
        );

        Assert.Equal(772m, cash.LineAmount);
        Assert.Equal(772m, cash.ChargedAmount);
        Assert.Equal(772m, cash.NetAmount);
    }
}
