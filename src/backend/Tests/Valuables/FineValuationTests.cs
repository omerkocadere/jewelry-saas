using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.ExchangeRates;
using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Tests.Valuables;

/// <summary>
/// The one rule the whole profit model rests on: what is this leg worth in has?
/// </summary>
/// <remarks>
/// <para>Every figure here is one the owner gave, on the shop's own numbers — has altın 7.000 ₺, 14K
/// counted at 570 milyem, a çeyrek at 1,605 has. They are pinned because a fiş's profit is the
/// difference between two of these sums, and a difference is far more sensitive than either side: a
/// milyem astray on the scrap turns a 0,054 gain into a 0,028 one and nothing on the screen looks
/// wrong.</para>
///
/// <para>No database and no rate feed — everything variable arrives on the board.</para>
/// </remarks>
public class FineValuationTests
{
    private const decimal HasAltinTry = 7_000m;
    private const decimal HasAltinUsd = 200m;
    private const decimal HasGumusTry = 60m;

    /// <summary>The shop counts 14K at 570 milyem, fifteen under the 585 hallmark.</summary>
    private const decimal Milyem14K = 0.570m;

    private const int CeyrekId = 7;
    private const decimal CeyrekHas = 1.605m;

    private static readonly DateTimeOffset ReadAt = new(2026, 9, 16, 11, 32, 0, TimeSpan.Zero);

    /// <summary>The shop's board as the Valuer would hand it over: both metals, its milyem, its coins.</summary>
    private static ValuationBoard Board(
        bool gold = true,
        bool silver = true,
        bool scrapConfigured = true,
        bool coinsKnown = true
    ) =>
        new()
        {
            GoldRates = gold
                ? new Dictionary<DisplayCurrency, FineRate>
                {
                    [DisplayCurrency.TRY] = new(HasAltinTry, PureGoldRateSource.Feed, ReadAt),
                    [DisplayCurrency.USD] = new(HasAltinUsd, PureGoldRateSource.Feed, ReadAt),
                }
                : new Dictionary<DisplayCurrency, FineRate>(),
            SilverRates = silver
                ? new Dictionary<DisplayCurrency, FineRate>
                {
                    [DisplayCurrency.TRY] = new(HasGumusTry, PureGoldRateSource.Feed, ReadAt),
                }
                : new Dictionary<DisplayCurrency, FineRate>(),
            ScrapPureFineness = scrapConfigured
                ? new Dictionary<Karat, decimal> { [Karat.Karat14] = Milyem14K }
                : new Dictionary<Karat, decimal>(),
            CoinPureGold = coinsKnown
                ? new Dictionary<int, decimal> { [CeyrekId] = CeyrekHas }
                : new Dictionary<int, decimal>(),
        };

    private static decimal? GoldOf(ValuableRef asset, decimal quantity, ValuationBoard? board = null) =>
        FineValuation.Of(asset, quantity, FineMetal.Gold, board ?? Board()).Fine;

    // ── Metal over the counter ────────────────────────────────────────────────

    [Fact]
    public void ScrapGold_CountsAtTheShopsOwnHasMilyem()
    {
        // 2,60 g of 14K at 570 milyem. The 585 hallmark is what it is made of; 570 is what the shop
        // counts it as, and the fifteen milyem between them is the money.
        Assert.Equal(1.482m, GoldOf(ValuableRef.ScrapGold(Karat.Karat14), 2.60m));
    }

    [Fact]
    public void ScrapGold_WithNoRowOfItsOwn_CountsAtTheHallmark()
    {
        // An unconfigured shop earns exactly nothing on the purchase rather than a margin nobody set.
        Assert.Equal(1.521m, GoldOf(ValuableRef.ScrapGold(Karat.Karat14), 2.60m, Board(scrapConfigured: false)));
    }

    [Fact]
    public void Coins_CountAtTheShopsHasCarpani()
    {
        Assert.Equal(3.210m, GoldOf(ValuableRef.Coin(CeyrekId), 2m));
    }

    [Fact]
    public void ACoinTheCatalogDoesNotCarry_IsUnvalued()
    {
        // Not zero: a retired coin sitting on an old row must leave its fiş uncomputed rather than
        // reported as having carried no gold at all.
        Assert.Null(GoldOf(ValuableRef.Coin(CeyrekId), 2m, Board(coinsKnown: false)));
    }

    [Fact]
    public void AGoldBar_CountsAtItsHallmark()
    {
        // A stamped bar is assayed, so there is no milyem spread to set and none to read.
        Assert.Equal(9.160m, GoldOf(ValuableRef.GoldBar(Karat.Karat22), 10m));
    }

    [Fact]
    public void ASilverBar_CountsAt999_InHasGumus()
    {
        var value = FineValuation.Of(ValuableRef.SilverBar(Karat.Silver999), 100m, FineMetal.Silver, Board());

        Assert.Equal(99.900m, value.Fine);
    }

    // ── Money ─────────────────────────────────────────────────────────────────

    [Fact]
    public void Cash_ConvertsAtTheFisMetalsOwnGramRate()
    {
        // 2.000 ₺ ÷ 7.000 = 0,285714… → 0,286.
        Assert.Equal(0.286m, GoldOf(ValuableRef.Cash(SettlementUnit.TRY), 2_000m));
    }

    [Fact]
    public void ForeignCash_ReadsThatCurrencysOwnHasRate()
    {
        // HAS_USD, not the lira rate with a cross applied — the feed quotes the pair directly, and
        // 100 $ at 200 $/g is half a gram whatever the lira did that minute.
        Assert.Equal(0.500m, GoldOf(ValuableRef.Cash(SettlementUnit.USD), 100m));
    }

    [Fact]
    public void ASilverFis_ConvertsItsLiraAtTheSilverRate()
    {
        var value = FineValuation.Of(ValuableRef.Cash(SettlementUnit.TRY), 3_000m, FineMetal.Silver, Board());

        // 3.000 ₺ ÷ 60 = 50 has gümüş. Never 3.000 ÷ 7.000: a silver fiş's profit is has gümüş and
        // stays there.
        Assert.Equal(50.000m, value.Fine);
    }

    [Fact]
    public void Sterling_IsUnvalued()
    {
        // Nothing quotes a has pair for GBP, so nothing can say what the note is worth in gold.
        Assert.Null(GoldOf(ValuableRef.Cash(SettlementUnit.GBP), 200m));
    }

    [Fact]
    public void WithNoRateAtAll_CashIsUnvalued()
    {
        // A feed outage leaves the fiş's profit uncomputed. It must never leave it understated.
        Assert.Null(GoldOf(ValuableRef.Cash(SettlementUnit.TRY), 2_000m, Board(gold: false)));
    }

    [Fact]
    public void APayout_KeepsItsSignThroughTheConversion()
    {
        Assert.Equal(-0.286m, FineValuation.OfMoney(-2_000m, DisplayCurrency.TRY, FineMetal.Gold, Board()).Fine);
    }

    // ── Pieces off the shelf ──────────────────────────────────────────────────

    [Fact]
    public void AGoldProduct_CountsAtItsMilyemPlusItsLabour()
    {
        // (0,272 + 0,585) × 2,00 = 1,714. No rate in the expression at all.
        Assert.Equal(1.714m, FineValuation.OfProduct(GoldRing(), FineMetal.Gold).Fine);
    }

    [Fact]
    public void ASilverProduct_CountsInHasGumus()
    {
        // (0,120 + 0,925) × 40,00 = 41,800 g of fine silver.
        Assert.Equal(41.800m, FineValuation.OfProduct(SilverBracelet(), FineMetal.Silver).Fine);
    }

    [Fact]
    public void AGramBasedRowMissingAField_IsUnvalued()
    {
        var incomplete = GoldRing();
        incomplete.Workmanship = null;

        Assert.Null(FineValuation.OfProduct(incomplete, FineMetal.Gold).Fine);
    }

    [Fact]
    public void AFixedCostPiece_HasNoHasValueAtAll()
    {
        // Its profit is money in its own currency — FixedCostProfit's question, not this one's.
        var watch = new Product
        {
            Code = "SAT-001",
            PricingMode = PricingMode.FixedCost,
            FixedCost = 100m,
            FixedCostCurrency = DisplayCurrency.EUR,
        };

        Assert.Throws<InvalidOperationException>(() => FineValuation.OfProduct(watch, FineMetal.Gold));
    }

    // ── What the fiş leaves on the account ────────────────────────────────────

    [Fact]
    public void AMoneyResidual_ConvertsLikeAnyOtherMoney()
    {
        Assert.Equal(0.286m, FineValuation.OfResidual(SettlementUnit.TRY, 2_000m, FineMetal.Gold, Board()).Fine);
    }

    [Fact]
    public void NothingLeftOnAccount_IsWorthNothing_EvenWithNoRate()
    {
        // A settled fiş during an outage. Unvalued here would take a barter's profit away over a rate
        // nothing on the document needs.
        var value = FineValuation.OfResidual(SettlementUnit.TRY, 0m, FineMetal.Gold, Board(gold: false));

        Assert.Equal(0m, value.Fine);

        // In any register: a zero in the other metal's grams names no debt to refuse.
        Assert.Equal(0m, FineValuation.OfResidual(SettlementUnit.PureSilverGram, 0m, FineMetal.Gold, Board()).Fine);
    }

    [Fact]
    public void AResidualAlreadyInGrams_IsTakenAsItIs()
    {
        // Converted once, at the rate the two of them agreed. Re-deriving it would restate the deal.
        var value = FineValuation.OfResidual(SettlementUnit.PureGoldGram, 12.4m, FineMetal.Gold, Board());

        Assert.Equal(12.400m, value.Fine);
    }

    [Fact]
    public void ASilverFisResidualInGrams_IsTakenAsItIs()
    {
        var value = FineValuation.OfResidual(SettlementUnit.PureSilverGram, 45m, FineMetal.Silver, Board());

        Assert.Equal(45.000m, value.Fine);
    }

    [Fact]
    public void AResidualInTheOtherMetalsGrams_IsRefused()
    {
        Assert.Throws<InvalidOperationException>(() =>
            FineValuation.OfResidual(SettlementUnit.PureSilverGram, 45m, FineMetal.Gold, Board())
        );
    }

    // ── The boundaries ────────────────────────────────────────────────────────

    [Fact]
    public void APieceFromTheOtherRegister_IsRefused()
    {
        // The silver bracelet's grams are fine silver. Handed back bare, a caller would add them to
        // the has altın column and every figure on the fiş would still look ordinary.
        Assert.Throws<InvalidOperationException>(
            () => FineValuation.OfProduct(SilverBracelet(), FineMetal.Gold)
        );

        Assert.Throws<InvalidOperationException>(() => FineValuation.OfProduct(GoldRing(), FineMetal.Silver));
    }

    [Fact]
    public void AMetalFromTheOtherRegister_IsRefused()
    {
        // The classifier has already refused the document; reaching here means a caller skipped it,
        // and silently valuing silver at the gold rate would look right on every screen.
        Assert.Throws<InvalidOperationException>(() =>
            FineValuation.Of(ValuableRef.SilverBar(Karat.Silver999), 100m, FineMetal.Gold, Board())
        );

        Assert.Throws<InvalidOperationException>(() =>
            FineValuation.Of(ValuableRef.Coin(CeyrekId), 2m, FineMetal.Silver, Board())
        );
    }

    [Fact]
    public void ANegativeQuantity_IsRefused()
    {
        // Quantities are unsigned here; direction is the caller's, and a negative one would flip a
        // leg from one side of the difference to the other.
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            FineValuation.Of(ValuableRef.ScrapGold(Karat.Karat14), -2.60m, FineMetal.Gold, Board())
        );
    }

    [Fact]
    public void EveryFigure_RoundsToThreeDecimalsAwayFromZero()
    {
        var board = Board() with { ScrapPureFineness = new Dictionary<Karat, decimal> { [Karat.Karat14] = 0.5005m } };

        // 1,0000 × 0,5005 = 0,5005 — half a milyem, which goes up rather than to the even neighbour.
        Assert.Equal(0.501m, GoldOf(ValuableRef.ScrapGold(Karat.Karat14), 1m, board));

        // And the rounding lands on the product, never on the unit: a lira is 0,000142857 has, which
        // is nothing on its own and 0,286 g fifty thousand times over.
        Assert.Equal(0.000m, GoldOf(ValuableRef.Cash(SettlementUnit.TRY), 1m));
    }

    private static Product GoldRing() =>
        new()
        {
            Code = "YZK-00007",
            PricingMode = PricingMode.GramBased,
            MetalType = MetalType.Gold,
            Purity = Karat.Karat14,
            NetWeight = 2.00m,
            Workmanship = 0.272m,
        };

    private static Product SilverBracelet() =>
        new()
        {
            Code = "BLZ-00012",
            PricingMode = PricingMode.GramBased,
            MetalType = MetalType.Silver,
            Purity = Karat.Silver925,
            NetWeight = 40.00m,
            Workmanship = 0.120m,
        };
}
