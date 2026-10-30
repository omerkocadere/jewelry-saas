using KuyumSmart.Application.Sales.Common;
using KuyumSmart.Application.Sales.CompleteSale;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.ExchangeRates;
using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Sales;
using KuyumSmart.Domain.Valuables;
using KuyumSmart.Tests.TestSupport;

namespace KuyumSmart.Tests.Sales;

/// <summary>
/// İşlem kârı: the has of everything that came in, less the has of everything that went out.
/// </summary>
/// <remarks>
/// <para>Every figure here is one the owner supplied, on the tenant's own board — has altın
/// <b>7.000 ₺</b>, 14 ayar counted at <b>570</b> milyem, a çeyrek at <b>1,605</b> has (bought at
/// 1,585, sold at 1,625), has gümüş <b>60 ₺</b>, and a euro at <b>45 ₺</b>. They are written out rather
/// than computed in the test because a jeweler checks them by hand, and because a profit is a
/// difference: a milyem astray on one side turns 0,054 into 0,028 with nothing on screen looking
/// wrong.</para>
///
/// <para>Documents are closed through <see cref="SaleDocument.Complete"/>, the one place the fold
/// happens, with lines built the way the handler builds them.</para>
/// </remarks>
public class SaleProfitTests
{
    private const int CeyrekId = 7;

    private static readonly DateTimeOffset ReadAt = new(2026, 9, 16, 11, 32, 0, TimeSpan.Zero);

    private static readonly SaleDocumentContext Counter = new(ReadAt, SellerId: 1, SellerFullName: "Muhammet");

    /// <summary>The tenant's board, as the Valuer would hand it over.</summary>
    private static ValuationBoard Board(bool goldInTry = true) =>
        new()
        {
            GoldRates = goldInTry
                ? new Dictionary<DisplayCurrency, FineRate>
                {
                    [DisplayCurrency.TRY] = new(7_000m, PureGoldRateSource.Feed, ReadAt),
                }
                : new Dictionary<DisplayCurrency, FineRate>(),
            SilverRates = new Dictionary<DisplayCurrency, FineRate>
            {
                [DisplayCurrency.TRY] = new(60m, PureGoldRateSource.Feed, ReadAt),
            },
            FineConversions = Boards.Conversions(
                scrap: new Dictionary<Karat, decimal> { [Karat.Karat14] = 0.570m },
                coins: new Dictionary<int, decimal> { [CeyrekId] = 1.605m }
            ),
        };

    private static FineSettlement Gold(ValuationBoard? board = null) => new(FineMetal.Gold, board ?? Board());

    private static FineSettlement Silver => new(FineMetal.Silver, Board());

    private static FineSettlement FixedCost => new(null, Board());

    /// <summary>14 ayar, 2,00 gr net — the stock card's has is <c>(işçilik + 0,585) × 2,00</c>.</summary>
    private static Product Ring(decimal workmanship) =>
        new()
        {
            Id = 1,
            Code = "YZK-00001",
            ProductName = "14 Ayar Yüzük",
            PricingMode = PricingMode.GramBased,
            MetalType = MetalType.Gold,
            Purity = Karat.Karat14,
            GrossWeight = 2.00m,
            NetWeight = 2.00m,
            Workmanship = workmanship,
            ProfitMargin = 30m,
        };

    /// <summary>Has 1,714 — <c>(0,272 + 0,585) × 2,00</c>.</summary>
    private static Product Ring1714 => Ring(0.272m);

    /// <summary>Has 1,370 — <c>(0,100 + 0,585) × 2,00</c>.</summary>
    private static Product Ring1370 => Ring(0.100m);

    private static SaleDocumentItem ProductOut(Product product, decimal price, FineSettlement settlement) =>
        SaleDocumentItem.ForProduct(product, price, PureMetal.GoldOf(product), settlement.OfProduct(product));

    private static SaleDocumentItem ValuableOut(
        ValuableRef asset,
        decimal quantity,
        decimal price,
        FineSettlement settlement
    ) =>
        SaleDocumentItem.ForValuable(
            asset,
            LinePricing.Of(PriceBasis.PerUnit, quantity, price),
            pureGoldGrams: 0m,
            settlement.Of(asset, quantity)
        );

    private static SaleDocumentTender Cash(
        decimal amount,
        FineSettlement settlement,
        SaleTenderCardTerms? card = null
    ) =>
        SaleDocumentTender.Take(
            card is null ? TenderKind.Cash : TenderKind.CreditCard,
            ValuableRef.Cash(SettlementUnit.TRY),
            LinePricing.Of(PriceBasis.PerUnit, quantity: amount, price: 1m),
            pureGoldGrams: 0m,
            settlement,
            standardAmount: amount,
            card: card,
            bankAccountId: card is null ? null : 9
        );

    /// <summary>2,60 gr of 14 ayar hurda, settled for <paramref name="agreed"/> as a lot.</summary>
    private static SaleDocumentTender Scrap(decimal agreed, FineSettlement settlement) =>
        SaleDocumentTender.Take(
            TenderKind.Gold,
            ValuableRef.Gold(Karat.Karat14),
            LinePricing.Of(PriceBasis.Lot, quantity: 2.60m, price: agreed),
            PureMetal.GoldGrams(Karat.Karat14, 2.60m),
            settlement,
            standardAmount: 10_374m
        );

    /// <summary>Closes the fiş exactly as the handler does: totals from the lines, residual valued on the board.</summary>
    private static SaleDocument Close(
        SaleKind kind,
        FineSettlement settlement,
        SaleDocumentItem[] items,
        SaleDocumentTender[] tenders,
        LedgerResidual? residual = null,
        DisplayCurrency currency = DisplayCurrency.TRY
    )
    {
        var totals = SaleTotals.Of(items, tenders);

        var left = residual ?? LedgerResidual.InMoney(currency.ToSettlementUnit(), totals.CurrentAccountAmount);

        return SaleDocument.Complete(
            documentNo: "F-2026-000418",
            storeId: 1,
            vaultId: 2,
            counterpartyId: totals.IsSettled ? null : 5,
            currency: currency,
            kind: kind,
            items: items,
            tenders: tenders,
            residual: left,
            seal: new SaleSeal(
                PureGoldRate: settlement.Board.RateFor(FineMetal.Gold, currency)?.Price,
                PureGoldRateSource: settlement.Board.RateFor(FineMetal.Gold, currency)?.Source,
                PureSilverRate: kind == SaleKind.Silver ? settlement.RateIn(currency)?.Price : null,
                CurrentAccountFineValue: settlement.OfResidual(left.Unit, left.Amount)
            ),
            context: Counter,
            identification: IdentificationStamps.Small
        );
    }

    private static (SettlementUnit Unit, decimal Amount) Only(SaleDocument document)
    {
        Assert.False(document.IsProfitUncomputed);
        var row = Assert.Single(document.Profits);
        return (row.Unit, row.Amount);
    }

    // ── #1 and #2: a ring against hurda and cash ──────────────────────────────

    [Fact]
    public void Example1_ARingAgainstHurdaAndCash_Earns0054()
    {
        var gold = Gold();

        // Out: the ring, 1,714. In: 2,60 gr × 0,570 = 1,482, and 2.000 ÷ 7.000 = 0,286.
        var document = Close(
            SaleKind.Gold,
            gold,
            [ProductOut(Ring1714, 12_000m, gold)],
            [Cash(2_000m, gold), Scrap(10_000m, gold)]
        );

        Assert.Equal(1.714m, document.Items.Single().FineValue);
        Assert.Equal(new decimal?[] { 0.286m, 1.482m }, document.Tenders.Select(t => t.FineValue));
        Assert.Equal((SettlementUnit.PureGoldGram, 0.054m), Only(document));
    }

    [Theory]
    [InlineData(12_000, 10_000)]
    [InlineData(9_000, 7_000)]
    public void Example1_TheAgreedPriceNeverEntersTheProfit(int ringPrice, int scrapAgreed)
    {
        // Whatever the ring was sold for, the tenant received 1,768 has of stuff for a 1,714 ring.
        var gold = Gold();

        var document = Close(
            SaleKind.Gold,
            gold,
            [ProductOut(Ring1714, ringPrice, gold)],
            [Cash(2_000m, gold), Scrap(scrapAgreed, gold)]
        );

        Assert.Equal(0m, document.CurrentAccountAmount);
        Assert.Equal((SettlementUnit.PureGoldGram, 0.054m), Only(document));
    }

    [Fact]
    public void Example2_TheSameFisWithA1370Ring_Earns0398()
    {
        var gold = Gold();

        var document = Close(
            SaleKind.Gold,
            gold,
            [ProductOut(Ring1370, 12_000m, gold)],
            [Cash(2_000m, gold), Scrap(10_000m, gold)]
        );

        Assert.Equal((SettlementUnit.PureGoldGram, 0.398m), Only(document));
    }

    // ── A card's commission ───────────────────────────────────────────────────

    [Fact]
    public void AStoreBorneCard_LowersTheProfitByWhatNeverArrived()
    {
        // ₺2.000 on a card at 2,5% the tenant bears: ₺1.950 lands, 0,279 has — not 0,286. The tenant
        // absorbs the ₺50 rather than chasing the customer for it, so the fiş closes at what landed.
        var gold = Gold();
        var card = Cash(2_000m, gold, new SaleTenderCardTerms(1, 2.5m, CommissionBearer.Store));

        var document = Close(SaleKind.Gold, gold, [ProductOut(Ring1714, 11_950m, gold)], [card, Scrap(10_000m, gold)]);

        Assert.Equal(1_950m, card.SettledQuantity);
        Assert.Equal(0.279m, card.FineValue);
        Assert.Equal(0m, document.CurrentAccountAmount);
        Assert.Equal((SettlementUnit.PureGoldGram, 0.047m), Only(document));
    }

    [Fact]
    public void AStoreBorneCut_LeftOnTheCustomersAccount_ComesBackAsAReceivable()
    {
        // The same card with the ring left at ₺12.000: the ₺50 the bank kept stays open on the
        // customer's account, and a receivable is has arriving — so the tenant is made whole again.
        var gold = Gold();
        var card = Cash(2_000m, gold, new SaleTenderCardTerms(1, 2.5m, CommissionBearer.Store));

        var document = Close(SaleKind.Gold, gold, [ProductOut(Ring1714, 12_000m, gold)], [card, Scrap(10_000m, gold)]);

        Assert.Equal(50m, document.CurrentAccountAmount);
        Assert.Equal(0.007m, document.CurrentAccountFineValue);
        Assert.Equal((SettlementUnit.PureGoldGram, 0.054m), Only(document));
    }

    [Fact]
    public void ACustomerBorneCard_LandsInFull_AndEarnsWhatCashWould()
    {
        var gold = Gold();
        var card = Cash(2_000m, gold, new SaleTenderCardTerms(1, 2.5m, CommissionBearer.Customer));

        var document = Close(SaleKind.Gold, gold, [ProductOut(Ring1714, 12_000m, gold)], [card, Scrap(10_000m, gold)]);

        Assert.Equal(0.286m, card.FineValue);
        Assert.Equal((SettlementUnit.PureGoldGram, 0.054m), Only(document));
    }

    // ── #3 and #4: sarrafiye both ways ────────────────────────────────────────

    [Fact]
    public void Example3_ACeyrekSoldFor11375_Earns0020()
    {
        // In: 11.375 ÷ 7.000 = 1,625 (the satış çarpanı). Out: the çeyrek at its has 1,605.
        var gold = Gold();

        var document = Close(
            SaleKind.Gold,
            gold,
            [ValuableOut(ValuableRef.Coin(CeyrekId), 1m, 11_375m, gold)],
            [Cash(11_375m, gold)]
        );

        Assert.Equal((SettlementUnit.PureGoldGram, 0.020m), Only(document));
    }

    [Fact]
    public void Example4_ACeyrekBoughtFor11095_Earns0020()
    {
        // In: the çeyrek at 1,605. Out: 11.095 ÷ 7.000 = 1,585 (the alış çarpanı).
        var gold = Gold();

        var coin = SaleDocumentTender.Take(
            TenderKind.GoldCoin,
            ValuableRef.Coin(CeyrekId),
            LinePricing.Of(PriceBasis.PerUnit, 1m, 11_095m),
            pureGoldGrams: 1.606664m,
            gold
        );

        var document = Close(
            SaleKind.Gold,
            gold,
            [ValuableOut(ValuableRef.Cash(SettlementUnit.TRY), 11_095m, 1m, gold)],
            [coin]
        );

        Assert.Equal(1.605m, coin.FineValue);
        Assert.Equal((SettlementUnit.PureGoldGram, 0.020m), Only(document));
    }

    // ── #5: silver ────────────────────────────────────────────────────────────

    [Fact]
    public void Example5_ASilverFis_EarnsHasGumus()
    {
        // A 925 bracelet of 45 g net with 75 milyem of işçilik: (0,075 + 0,925) × 45 = 45,000 has
        // gümüş out. ₺3.000 in at GUMUS_TL 60 = 50,000 has gümüş.
        var bracelet = new Product
        {
            Id = 2,
            Code = "BLZ-00001",
            PricingMode = PricingMode.GramBased,
            MetalType = MetalType.Silver,
            Purity = Karat.Silver925,
            GrossWeight = 45m,
            NetWeight = 45m,
            Workmanship = 0.075m,
        };

        var silver = Silver;

        var document = Close(
            SaleKind.Silver,
            silver,
            [SaleDocumentItem.ForProduct(bracelet, 3_000m, 0m, silver.OfProduct(bracelet))],
            [Cash(3_000m, silver)]
        );

        Assert.Equal(45.000m, document.Items.Single().FineValue);
        Assert.Equal(50.000m, document.Tenders.Single().FineValue);
        Assert.Equal((SettlementUnit.PureSilverGram, 5.000m), Only(document));

        // Sealed on a silver fiş: every lira on it was converted at this.
        Assert.Equal(60m, document.PureSilverRate);
        Assert.Equal(SaleKind.Silver, document.Kind);
    }

    [Fact]
    public void AGoldFis_SealsNoSilverRate()
    {
        var gold = Gold();

        var document = Close(SaleKind.Gold, gold, [ProductOut(Ring1714, 12_000m, gold)], [Cash(12_000m, gold)]);

        Assert.Null(document.PureSilverRate);
        Assert.Equal(7_000m, document.PureGoldRate);
    }

    // ── #6: a fixed-cost piece ────────────────────────────────────────────────

    private static readonly Dictionary<DisplayCurrency, decimal?> TryIntoEuro = new()
    {
        [DisplayCurrency.TRY] = 1m / 45m,
    };

    private static readonly Dictionary<DisplayCurrency, decimal?> Nothing = [];

    private static Product Watch(decimal cost = 100m, DisplayCurrency currency = DisplayCurrency.EUR) =>
        new()
        {
            Id = 3,
            Code = "SAT-00001",
            ProductName = "Saat",
            PricingMode = PricingMode.FixedCost,
            FixedCostInfo = new FixedCostInfo(cost, currency),
            ProfitMargin = 100m,
        };

    [Fact]
    public void Example6_AWatchBoughtFor100EuroAndSoldFor200_Earns100Euro()
    {
        var watch = SaleDocumentItem.ForFixedCostProduct(Watch(), 200m, DisplayCurrency.EUR, Nothing);

        var document = Close(
            SaleKind.FixedCost,
            FixedCost,
            [watch],
            [
                SaleDocumentTender.Take(
                    TenderKind.Cash,
                    ValuableRef.Cash(SettlementUnit.EUR),
                    LinePricing.Of(PriceBasis.PerUnit, 200m, 1m),
                    0m,
                    FixedCost
                ),
            ],
            currency: DisplayCurrency.EUR
        );

        Assert.Equal(100m, watch.CostAmount);
        Assert.Equal(DisplayCurrency.EUR, watch.CostCurrency);
        Assert.Equal(100.00m, watch.Profit);
        Assert.Equal((SettlementUnit.EUR, 100.00m), Only(document));
    }

    [Fact]
    public void Example6_SoldFor9000LiraAtFortyFive_StillEarns100Euro()
    {
        // 9.000 ₺ is 200 € at 45, whatever lira changed hands.
        var watch = SaleDocumentItem.ForFixedCostProduct(Watch(), 9_000m, DisplayCurrency.TRY, TryIntoEuro);

        var document = Close(SaleKind.FixedCost, FixedCost, [watch], [Cash(9_000m, FixedCost)]);

        Assert.Equal((SettlementUnit.EUR, 100.00m), Only(document));

        // Nothing on a fixed-cost fiş is measured in has.
        Assert.Null(watch.FineValue);
        Assert.Null(document.Tenders.Single().FineValue);
        Assert.Null(document.CurrentAccountFineValue);
    }

    [Fact]
    public void Example6_ACardCommissionNeverEntersAFixedCostProfit()
    {
        var watch = SaleDocumentItem.ForFixedCostProduct(Watch(), 9_000m, DisplayCurrency.TRY, TryIntoEuro);
        var card = Cash(9_000m, FixedCost, new SaleTenderCardTerms(1, 2.5m, CommissionBearer.Store));

        var document = Close(SaleKind.FixedCost, FixedCost, [watch], [card]);

        Assert.Equal((SettlementUnit.EUR, 100.00m), Only(document));
    }

    [Fact]
    public void Example6_AEuroAndALiraPiece_ReportTwoRowsAndNeverAddThem()
    {
        var watch = SaleDocumentItem.ForFixedCostProduct(Watch(), 9_000m, DisplayCurrency.TRY, TryIntoEuro);
        var strap = SaleDocumentItem.ForFixedCostProduct(
            Watch(cost: 500m, currency: DisplayCurrency.TRY),
            800m,
            DisplayCurrency.TRY,
            Nothing
        );

        var document = Close(SaleKind.FixedCost, FixedCost, [watch, strap], [Cash(9_800m, FixedCost)]);

        Assert.False(document.IsProfitUncomputed);
        Assert.Equal(
            new[] { (SettlementUnit.TRY, 300.00m), (SettlementUnit.EUR, 100.00m) },
            document.Profits.Select(p => (p.Unit, p.Amount))
        );
    }

    [Fact]
    public void AFixedCostFis_GivingChangeBack_EarnsWhatThePieceEarned()
    {
        // ₺10.000 handed over for a ₺9.000 watch, ₺1.000 counted back: the change settles the sale
        // and is not a line the tenant earned on.
        var watch = SaleDocumentItem.ForFixedCostProduct(Watch(), 9_000m, DisplayCurrency.TRY, TryIntoEuro);

        var document = Close(
            SaleKind.FixedCost,
            FixedCost,
            [watch, ValuableOut(ValuableRef.Cash(SettlementUnit.TRY), 1_000m, 1m, FixedCost)],
            [Cash(10_000m, FixedCost)]
        );

        Assert.Equal((SettlementUnit.EUR, 100.00m), Only(document));
    }

    [Fact]
    public void AFixedCostFis_WithNoCrossRate_IsUncomputed()
    {
        var watch = SaleDocumentItem.ForFixedCostProduct(Watch(), 9_000m, DisplayCurrency.TRY, Nothing);

        var document = Close(SaleKind.FixedCost, FixedCost, [watch], [Cash(9_000m, FixedCost)]);

        Assert.Null(watch.Profit);
        Assert.True(document.IsProfitUncomputed);
        Assert.Empty(document.Profits);
    }

    [Fact]
    public void AFixedCostPieceWithNoCostOnItsCard_IsUncomputedRatherThanPureProfit()
    {
        var bare = Watch();
        bare.FixedCostInfo = null;

        var line = SaleDocumentItem.ForFixedCostProduct(bare, 9_000m, DisplayCurrency.TRY, TryIntoEuro);

        var document = Close(SaleKind.FixedCost, FixedCost, [line], [Cash(9_000m, FixedCost)]);

        Assert.Null(line.CostAmount);
        Assert.True(document.IsProfitUncomputed);
    }

    // ── Veresiye ──────────────────────────────────────────────────────────────

    [Fact]
    public void AReceivable_IsHasComingIn()
    {
        // A 1,714 ring for ₺12.000: ₺7.000 in cash (1,000) and ₺5.000 on account (0,714).
        var gold = Gold();

        var document = Close(SaleKind.Gold, gold, [ProductOut(Ring1714, 12_000m, gold)], [Cash(7_000m, gold)]);

        Assert.Equal(5_000m, document.CurrentAccountAmount);
        Assert.Equal(0.714m, document.CurrentAccountFineValue);
        Assert.Equal((SettlementUnit.PureGoldGram, 0.000m), Only(document));
    }

    [Fact]
    public void APayable_IsHasGoingOut()
    {
        // A hurda bought for ₺10.374: ₺5.374 counted out (0,768) and ₺5.000 owed (0,714), against
        // 1,482 of scrap in.
        var gold = Gold();

        var document = Close(
            SaleKind.Gold,
            gold,
            [ValuableOut(ValuableRef.Cash(SettlementUnit.TRY), 5_374m, 1m, gold)],
            [Scrap(10_374m, gold)]
        );

        Assert.Equal(-5_000m, document.CurrentAccountAmount);
        Assert.Equal(-0.714m, document.CurrentAccountFineValue);
        Assert.Equal((SettlementUnit.PureGoldGram, 0.000m), Only(document));
    }

    [Fact]
    public void ADebtAlreadyInHasGrams_IsCountedAsIs()
    {
        // ₺5.000 carried in grams at 6.250 is 0,800 has, and that is what the two of them agreed. Re-
        // deriving it at the board's 7.000 would say 0,714 and restate the deal.
        var gold = Gold();
        var residual = LedgerResidual.InMetal(SettlementUnit.PureGoldGram, 5_000m, 6_250m);

        var document = Close(
            SaleKind.Gold,
            gold,
            [ProductOut(Ring1714, 12_000m, gold)],
            [Cash(7_000m, gold)],
            residual
        );

        Assert.Equal(0.800m, document.CurrentAccountFineValue);
        Assert.Equal((SettlementUnit.PureGoldGram, 0.086m), Only(document));
    }

    // ── What cannot be valued ─────────────────────────────────────────────────

    [Fact]
    public void ACashLegWithNoRate_LeavesTheWholeFisUncomputed()
    {
        // The ring is still 1,714 — no rate in it — but nothing can say what the lira were worth.
        var outage = Gold(Board(goldInTry: false));

        var document = Close(SaleKind.Gold, outage, [ProductOut(Ring1714, 12_000m, outage)], [Cash(12_000m, outage)]);

        Assert.Equal(1.714m, document.Items.Single().FineValue);
        Assert.Null(document.Tenders.Single().FineValue);
        Assert.True(document.IsProfitUncomputed);
        Assert.Empty(document.Profits);

        // The sale itself stands, sealed with no rate.
        Assert.Equal(SaleDocumentStatus.Completed, document.Status);
        Assert.Null(document.PureGoldRate);
        Assert.Null(document.PureGoldRateSource);
    }

    [Fact]
    public void ABarterDuringAnOutage_NeedsNoRate_AndIsComputed()
    {
        // 2,60 gr of hurda in (1,482) for a çeyrek out (1,605), not a lira on the fiş — nothing here
        // is priced by the feed, so its silence costs the document nothing.
        var outage = Gold(Board(goldInTry: false));

        var hurda = SaleDocumentTender.Take(
            TenderKind.Gold,
            ValuableRef.Gold(Karat.Karat14),
            LinePricing.Of(PriceBasis.Lot, 2.60m, 11_375m),
            PureMetal.GoldGrams(Karat.Karat14, 2.60m),
            outage
        );

        var document = Close(
            SaleKind.Gold,
            outage,
            [ValuableOut(ValuableRef.Coin(CeyrekId), 1m, 11_375m, outage)],
            [hurda]
        );

        Assert.Equal(0m, document.CurrentAccountFineValue);
        Assert.Equal((SettlementUnit.PureGoldGram, -0.123m), Only(document));
    }

    [Fact]
    public void AnUnvaluedResidual_LeavesTheWholeFisUncomputed()
    {
        var outage = Gold(Board(goldInTry: false));
        var ring = ProductOut(Ring1714, 12_000m, outage);

        var document = SaleDocument.Complete(
            "F-2026-000419",
            1,
            2,
            counterpartyId: 5,
            DisplayCurrency.TRY,
            SaleKind.Gold,
            [ring],
            [],
            LedgerResidual.InMoney(SettlementUnit.TRY, 12_000m),
            new SaleSeal(null, null, null, CurrentAccountFineValue: null),
            Counter,
            IdentificationStamps.Small
        );

        Assert.True(document.IsProfitUncomputed);
        Assert.Empty(document.Profits);
    }

    // ── Which kind of fiş — all four leg sources ──────────────────────────────

    private static readonly Dictionary<int, Product> Shelf = new()
    {
        [1] = Ring1714,
        [3] = Watch(),
        [4] = new Product
        {
            Id = 4,
            Code = "BLZ-00002",
            PricingMode = PricingMode.GramBased,
            MetalType = MetalType.Silver,
            Purity = Karat.Silver925,
            NetWeight = 10m,
            Workmanship = 0.050m,
        },
    };

    private static SaleItemInput ShelfItem(int productId) =>
        new(productId, null, null, null, null, 1m, PriceBasis.PerUnit, 1_000m, null);

    private static SaleTenderInput CashIn(decimal amount) =>
        new(TenderKind.Cash, SettlementUnit.TRY, null, null, amount, PriceBasis.PerUnit, 1m, null, null, null);

    private static CompleteSaleDocumentCommand Fis(
        SaleItemInput[] items,
        SaleTenderInput[] tenders,
        SettlementUnit? residualUnit = null
    ) => new(2, 5, DisplayCurrency.TRY, residualUnit, null, null, items, tenders, Guid.NewGuid());

    private static Result<SaleKind> Classify(CompleteSaleDocumentCommand command) =>
        CompleteSaleDocumentCommandHandler.Classify(command, Shelf);

    [Fact]
    public void AFisWhoseOnlySilverIsTheResidual_IsASilverFis_NotAGoldOne()
    {
        // Banknotes in and a has gümüş debt left behind. With the residual forgotten this reads as a
        // money-only fiş — a gold one — and its lira would be valued at the gold rate.
        var kind = Classify(Fis([], [CashIn(3_000m)], SettlementUnit.PureSilverGram));

        Assert.Equal(SaleKind.Silver, kind.Value);
    }

    [Fact]
    public void APaidUpSilverFis_IgnoresAGramToggleLeftOverFromTheLastSale()
    {
        // A ₺1.000 bracelet paid ₺1.000 in cash, with the POS still set to "has altın" from the fiş
        // before. Nothing is left on account, so the toggle names no debt and constrains nothing.
        var kind = Classify(Fis([ShelfItem(4)], [CashIn(1_000m)], SettlementUnit.PureGoldGram));

        Assert.Equal(SaleKind.Silver, kind.Value);
    }

    [Fact]
    public void APaidUpFis_IsJudgedOnWhatLands_NotOnWhatWasTyped()
    {
        // ₺1.000 typed on a 2,5% card the tenant bears lands ₺975 — exactly the bracelet's agreed price,
        // so this fiş settles and the stale gram toggle is ignored like any other.
        var card = new SaleTenderInput(
            TenderKind.CreditCard,
            SettlementUnit.TRY,
            null,
            null,
            1_000m,
            PriceBasis.PerUnit,
            1m,
            new SaleTenderCardInput(1, 2.5m, CommissionBearer.Store),
            9,
            null
        );
        var bracelet = new SaleItemInput(4, null, null, null, null, 1m, PriceBasis.PerUnit, 975m, null);

        var kind = Classify(Fis([bracelet], [card], SettlementUnit.PureGoldGram));

        Assert.Equal(SaleKind.Silver, kind.Value);
    }

    [Fact]
    public void TheSameSilverFis_LeavingAHasAltinDebt_IsRefused()
    {
        // ₺500 of the ₺1.000 left on account in has altın: now the register names a real debt, in the
        // wrong metal.
        var kind = Classify(Fis([ShelfItem(4)], [CashIn(500m)], SettlementUnit.PureGoldGram));

        Assert.Equal(SaleErrors.MixedKinds, kind.Error);
    }

    [Fact]
    public void AGoldRingLeavingAHasGumusDebt_IsRefused()
    {
        var kind = Classify(Fis([ShelfItem(1)], [CashIn(500m)], SettlementUnit.PureSilverGram));

        Assert.Equal(SaleErrors.MixedKinds, kind.Error);
    }

    [Fact]
    public void AGoldRingAndASilverBracelet_AreRefused()
    {
        var kind = Classify(Fis([ShelfItem(1), ShelfItem(4)], [CashIn(2_000m)]));

        Assert.Equal(SaleErrors.MixedKinds, kind.Error);
    }

    [Fact]
    public void AWatchPaidForInHurda_IsRefused()
    {
        var hurda = new SaleTenderInput(
            TenderKind.Gold,
            null,
            Karat.Karat14,
            null,
            2.60m,
            PriceBasis.Lot,
            1_000m,
            null,
            null,
            null
        );

        var kind = Classify(Fis([ShelfItem(3)], [hurda]));

        Assert.Equal(SaleErrors.MixedKinds, kind.Error);
    }

    [Fact]
    public void ADrawerCeyrekBesideAWatch_IsRefused()
    {
        var ceyrek = new SaleItemInput(
            null,
            ValuableKind.GoldCoin,
            null,
            null,
            CeyrekId,
            1m,
            PriceBasis.PerUnit,
            11_375m,
            null
        );

        var kind = Classify(Fis([ShelfItem(3), ceyrek], [CashIn(12_375m)]));

        Assert.Equal(SaleErrors.MixedKinds, kind.Error);
    }

    [Fact]
    public void AWatchSettledInLiraOnAccount_IsAFixedCostFis()
    {
        var kind = Classify(Fis([ShelfItem(3)], [CashIn(500m)], SettlementUnit.TRY));

        Assert.Equal(SaleKind.FixedCost, kind.Value);
    }

    [Fact]
    public void AFisOfNothingButMoney_IsAGoldFis()
    {
        var change = new SaleItemInput(
            null,
            ValuableKind.Cash,
            SettlementUnit.TRY,
            null,
            null,
            400m,
            PriceBasis.PerUnit,
            1m,
            null
        );

        Assert.Equal(SaleKind.Gold, Classify(Fis([change], [CashIn(400m)])).Value);
    }
}
