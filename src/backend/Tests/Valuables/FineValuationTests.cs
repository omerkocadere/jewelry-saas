using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.ExchangeRates;
using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Tests.Valuables;

/// <summary>
/// The one rule the whole profit model rests on: what is this leg worth in has?
/// </summary>
/// <remarks>
/// <para>Every figure here is one the owner gave, on the tenant's own numbers — has altın 7.000 ₺, 14K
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

    /// <summary>The tenant counts 14K at 570 milyem, fifteen under the 585 hallmark.</summary>
    private const decimal Milyem14K = 0.570m;

    private const int CeyrekId = 7;
    private const decimal CeyrekHas = 1.605m;

    private static readonly DateTimeOffset ReadAt = new(2026, 9, 16, 11, 32, 0, TimeSpan.Zero);

    /// <summary>The tenant's board as the Valuer would hand it over: both metals, its çarpanları.</summary>
    /// <remarks>
    /// <b>Already resolved, because that is what a board is.</b> Every fallback — the tenant's own figure
    /// where it set one, the hallmark where it did not — is spent by <see cref="ValuationRates"/> while
    /// the board is built, so a valuable missing from this table is not an unconfigured one but one
    /// nothing can speak for at all. That is how a retired coin reaches a fiş as unvalued rather than as
    /// having carried no gold.
    /// </remarks>
    private static ValuationBoard Board(
        bool gold = true,
        bool silver = true,
        bool scrapConfigured = true,
        bool coinsKnown = true
    )
    {
        var conversions = new Dictionary<ValuableRef, decimal>
        {
            [ValuableRef.Gold(Karat.Karat14)] = scrapConfigured ? Milyem14K : Karat.Karat14.GetFineness(),
            [ValuableRef.Gold(Karat.Karat22)] = Karat.Karat22.GetFineness(),
            [ValuableRef.Gold(Karat.Karat24)] = Karat.Karat24.GetFineness(),
            [ValuableRef.SilverBar(Karat.Silver999)] = Karat.Silver999.GetFineness(),
        };

        if (coinsKnown)
            conversions[ValuableRef.Coin(CeyrekId)] = CeyrekHas;

        return new ValuationBoard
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
            FineConversions = conversions,
        };
    }

    /// <summary>The tenant's board with one valuable counted at <paramref name="fineGramsPerUnit"/>.</summary>
    private static ValuationBoard BoardCounting(ValuableRef asset, decimal fineGramsPerUnit) =>
        Board() with
        {
            FineConversions = new Dictionary<ValuableRef, decimal> { [asset] = fineGramsPerUnit },
        };

    private static decimal? GoldOf(ValuableRef asset, decimal quantity, ValuationBoard? board = null) =>
        FineValuation.Of(asset, quantity, FineMetal.Gold, board ?? Board());

    // ── Metal over the counter ────────────────────────────────────────────────

    [Fact]
    public void Gold_CountsAtTheTenantsOwnHasMilyem()
    {
        // 2,60 g of 14K at 570 milyem. The 585 hallmark is what it is made of; 570 is what the tenant
        // counts it as, and the fifteen milyem between them is the money.
        Assert.Equal(1.482m, GoldOf(ValuableRef.Gold(Karat.Karat14), 2.60m));
    }

    [Fact]
    public void Gold_WithNoRowOfItsOwn_CountsAtTheHallmark()
    {
        // An unconfigured tenant earns exactly nothing on the purchase rather than a margin nobody set.
        Assert.Equal(1.521m, GoldOf(ValuableRef.Gold(Karat.Karat14), 2.60m, Board(scrapConfigured: false)));
    }

    [Fact]
    public void Coins_CountAtTheTenantsHasCarpani()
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
    public void GramGold_WithNoRowOfItsOwn_CountsAtItsHallmark()
    {
        Assert.Equal(9.160m, GoldOf(ValuableRef.Gold(Karat.Karat22), 10m));
    }

    /// <summary>
    /// <b>A gram altın counts at the tenant's own çarpan, exactly as a çeyrek does</b> — at or under its 995
    /// hallmark, where the tenant counts any gold it takes in: a refinery pays for the metal and not a milyem
    /// more, so the settings refuse a çarpan over the mark. Only its satış may pass it.
    /// </summary>
    /// <remarks>
    /// This was the one instrument with no figure of its own: the bar read <c>PureMetal.GoldGrams</c>
    /// and never the board, so there was nowhere for a tenant to say otherwise.
    /// </remarks>
    [Fact]
    public void GramGold_CountsAtTheTenantsOwnCarpan_NotItsHallmark()
    {
        var board = BoardCounting(ValuableRef.Gold(Karat.Karat24), 0.990m);

        Assert.Equal(9.900m, GoldOf(ValuableRef.Gold(Karat.Karat24), 10m, board));
    }

    [Fact]
    public void ASilverBar_WithNoRowOfItsOwn_CountsAt999_InHasGumus()
    {
        var value = FineValuation.Of(ValuableRef.SilverBar(Karat.Silver999), 100m, FineMetal.Silver, Board());

        Assert.Equal(99.900m, value);
    }

    /// <summary>
    /// <b>The silver bar gets its own çarpan too — and 999 is a hallmark, not a ceiling.</b> It is the one
    /// figure a tenant may count over its mark: a certified bar changes hands above its metal content, so a
    /// tenant booking one at 999 understates what it holds and hands the premium away the first time it
    /// sells one.
    /// </summary>
    [Fact]
    public void ASilverBar_CountsAtTheTenantsOwnCarpan()
    {
        var board = BoardCounting(ValuableRef.SilverBar(Karat.Silver999), 1.002m);

        var value = FineValuation.Of(ValuableRef.SilverBar(Karat.Silver999), 100m, FineMetal.Silver, board);

        Assert.Equal(100.200m, value);
    }

    /// <summary>
    /// A valuable the board cannot speak for is unvalued, whatever family it belongs to — the coin case
    /// above is the one that happens, and this is the rule behind it.
    /// </summary>
    [Fact]
    public void AValuableTheBoardHasNoCarpanFor_IsUnvalued()
    {
        var board = BoardCounting(ValuableRef.Gold(Karat.Karat14), Milyem14K);

        Assert.Null(GoldOf(ValuableRef.Gold(Karat.Karat22), 10m, board));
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
        Assert.Equal(50.000m, value);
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
        Assert.Equal(-0.286m, FineValuation.OfMoney(-2_000m, DisplayCurrency.TRY, FineMetal.Gold, Board()));
    }

    // ── Pieces off the shelf ──────────────────────────────────────────────────

    [Fact]
    public void AGoldProduct_CountsAtItsMilyemPlusItsLabour()
    {
        // (0,272 + 0,585) × 2,00 = 1,714. No rate in the expression at all.
        Assert.Equal(1.714m, FineValuation.OfProduct(GoldRing(), FineMetal.Gold));
    }

    [Fact]
    public void ASilverProduct_CountsInHasGumus()
    {
        // (0,120 + 0,925) × 40,00 = 41,800 g of fine silver.
        Assert.Equal(41.800m, FineValuation.OfProduct(SilverBracelet(), FineMetal.Silver));
    }

    [Fact]
    public void AGramBasedRowMissingAField_IsUnvalued()
    {
        var incomplete = GoldRing();
        incomplete.Workmanship = null;

        Assert.Null(FineValuation.OfProduct(incomplete, FineMetal.Gold));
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
        Assert.Equal(0.286m, FineValuation.OfResidual(SettlementUnit.TRY, 2_000m, FineMetal.Gold, Board()));
    }

    [Fact]
    public void NothingLeftOnAccount_IsWorthNothing_EvenWithNoRate()
    {
        // A settled fiş during an outage. Unvalued here would take a barter's profit away over a rate
        // nothing on the document needs.
        var value = FineValuation.OfResidual(SettlementUnit.TRY, 0m, FineMetal.Gold, Board(gold: false));

        Assert.Equal(0m, value);

        // In any register: a zero in the other metal's grams names no debt to refuse.
        Assert.Equal(0m, FineValuation.OfResidual(SettlementUnit.PureSilverGram, 0m, FineMetal.Gold, Board()));
    }

    [Fact]
    public void AResidualAlreadyInGrams_IsTakenAsItIs()
    {
        // Converted once, at the rate the two of them agreed. Re-deriving it would restate the deal.
        var value = FineValuation.OfResidual(SettlementUnit.PureGoldGram, 12.4m, FineMetal.Gold, Board());

        Assert.Equal(12.400m, value);
    }

    [Fact]
    public void ASilverFisResidualInGrams_IsTakenAsItIs()
    {
        var value = FineValuation.OfResidual(SettlementUnit.PureSilverGram, 45m, FineMetal.Silver, Board());

        Assert.Equal(45.000m, value);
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
        Assert.Throws<InvalidOperationException>(() => FineValuation.OfProduct(SilverBracelet(), FineMetal.Gold));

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
            FineValuation.Of(ValuableRef.Gold(Karat.Karat14), -2.60m, FineMetal.Gold, Board())
        );
    }

    [Fact]
    public void EveryFigure_RoundsToThreeDecimalsAwayFromZero()
    {
        var board = BoardCounting(ValuableRef.Gold(Karat.Karat14), 0.5005m);

        // 1,0000 × 0,5005 = 0,5005 — half a milyem, which goes up rather than to the even neighbour.
        Assert.Equal(0.501m, GoldOf(ValuableRef.Gold(Karat.Karat14), 1m, board));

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
