using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Tests.Valuables;

/// <summary>
/// Pins how a tenant's own buying and selling rates are resolved, and what happens when it has none.
/// </summary>
/// <remarks>
/// A tenant that has not configured its rates must still be able to take gold over the counter. The
/// safe default is the hallmark itself: it prices the metal at exactly what it is, so the tenant makes
/// no margin but never accidentally buys at a loss. Silently inventing a margin would be worse —
/// a jeweler would find the tenant paying less than agreed, with nothing on screen saying why.
/// </remarks>
public class ValuationRatesTests
{
    [Fact]
    public void PayableFineness_FallsBackToTheHallmark_WhenTheTenantHasNoRate()
    {
        Assert.Equal(
            KaratFineness.Karat22Fineness,
            ValuationRates.PayableFineness(Karat.Karat22, rate: null, ValuationSide.Buy)
        );
    }

    [Fact]
    public void PayableFineness_UsesTheTenantsBuyingRate()
    {
        var rate = new TenantGoldRate
        {
            Purity = Karat.Karat22,
            BuyFineness = 0.890m,
            SellFineness = 0.925m,
        };

        Assert.Equal(0.890m, ValuationRates.PayableFineness(Karat.Karat22, rate, ValuationSide.Buy));
    }

    [Fact]
    public void PayableFineness_UsesTheTenantsSellingRate_OnTheOtherSide()
    {
        var rate = new TenantGoldRate
        {
            Purity = Karat.Karat22,
            BuyFineness = 0.890m,
            SellFineness = 0.925m,
        };

        Assert.Equal(0.925m, ValuationRates.PayableFineness(Karat.Karat22, rate, ValuationSide.Sell));
    }

    /// <summary>One routine reads a gold row and a silver bar row alike: both are an alış, a satış and a çarpan.</summary>
    [Fact]
    public void PayableFineness_ReadsASilverBarRowTheSameWay()
    {
        var bar = new TenantSilverBarRate
        {
            Purity = Karat.Silver999,
            BuyFineness = 0.990m,
            SellFineness = 1.005m,
        };

        Assert.Equal(0.990m, ValuationRates.PayableFineness(Karat.Silver999, bar, ValuationSide.Buy));
        Assert.Equal(1.005m, ValuationRates.PayableFineness(Karat.Silver999, bar, ValuationSide.Sell));
    }

    [Fact]
    public void PureFineness_FallsBackToTheHallmark_WhenTheTenantHasNoRate()
    {
        // The has milyem a fiş measures its profit against. At the hallmark, a purchase paid for at the
        // hallmark earns exactly nothing — which is the honest answer for a tenant that configured nothing.
        var defaults = ValuationRates.DefaultGoldRates().ToList();

        Assert.All(defaults, r => Assert.Equal(r.Purity.GetFineness(), r.PureFineness));
    }

    [Fact]
    public void DefaultRates_ForATenant_MirrorTheHallmarkOnAllThreeFigures()
    {
        // What a new tenant starts with: every gold karat present, no margin baked in, ready to edit.
        var defaults = ValuationRates.DefaultGoldRates().ToList();

        Assert.Equal(KaratFineness.GoldKarats.Count, defaults.Count);
        Assert.All(
            defaults,
            r =>
            {
                Assert.Equal(r.Purity.GetFineness(), r.BuyFineness);
                Assert.Equal(r.Purity.GetFineness(), r.SellFineness);
                Assert.Equal(r.Purity.GetFineness(), r.PureFineness);
            }
        );
    }

    [Fact]
    public void DefaultRates_CoverEveryGoldKarat_AndNoSilverPurity()
    {
        // Scrap is only gold. A silver row on the sheet would be a milyem that prices nothing.
        var covered = ValuationRates.DefaultGoldRates().Select(r => r.Purity).ToHashSet();

        Assert.Equal(KaratFineness.GoldKarats.ToHashSet(), covered);
    }

    /// <summary>
    /// <see cref="ValuationRates.FineConversions"/> with the families this test does not care about left
    /// empty.
    /// </summary>
    /// <remarks>
    /// The method itself takes all four deliberately — a fifth family of valuable should not be able to
    /// slip past a caller — so the convenience lives here rather than on it. Optional parameters cannot
    /// be spelled <c>[]</c> either: dictionary expressions over <c>IReadOnlyDictionary</c> are a C# 15
    /// proposal, not something this compiler accepts.
    /// </remarks>
    private static IReadOnlyDictionary<ValuableRef, decimal> Conversions(
        IReadOnlyDictionary<Karat, TenantGoldRate>? gold = null,
        IReadOnlyDictionary<Karat, TenantSilverBarRate>? silverBars = null,
        IReadOnlyDictionary<int, GoldCoin>? coins = null,
        IReadOnlyDictionary<int, TenantCoinRate>? coinRates = null
    ) =>
        ValuationRates.FineConversions(
            gold ?? new Dictionary<Karat, TenantGoldRate>(),
            silverBars ?? new Dictionary<Karat, TenantSilverBarRate>(),
            coins ?? new Dictionary<int, GoldCoin>(),
            coinRates ?? new Dictionary<int, TenantCoinRate>()
        );

    // ── Bullion's own çarpan ──────────────────────────────────────────────────

    [Fact]
    public void CountedFineness_FallsBackToTheHallmark_WhenTheTenantHasNoRate()
    {
        Assert.Equal(KaratFineness.Karat22Fineness, ValuationRates.CountedFineness(Karat.Karat22, rate: null));
    }

    [Fact]
    public void CountedFineness_UsesTheTenantsCarpan_OnABarAsOnGold()
    {
        var bar = new TenantSilverBarRate { Purity = Karat.Silver999, PureFineness = 1.002m };

        Assert.Equal(1.002m, ValuationRates.CountedFineness(Karat.Silver999, bar));
    }

    /// <summary>The silver bar exists at 999 and nowhere else; gram altın is the 24K row of the gold sheet.</summary>
    [Fact]
    public void DefaultSilverBarRates_CoverTheOneHallmarkABarIsHeldAt_AndNothingElse()
    {
        var covered = ValuationRates.DefaultSilverBarRates().Select(r => r.Purity).ToHashSet();

        Assert.Equal(KaratFineness.SilverBarKarats.ToHashSet(), covered);
        Assert.All(ValuationRates.DefaultSilverBarRates(), r => Assert.Equal(r.Purity.GetFineness(), r.PureFineness));
    }

    // ── The whole table ───────────────────────────────────────────────────────

    /// <summary>
    /// <b>Every fallback is spent here</b>, so a board answers for a hallmark the tenant has never
    /// touched and an absent key means "nothing can speak for this" rather than "not configured yet".
    /// </summary>
    [Fact]
    public void FineConversions_CoverEveryHallmarkTheMarketTrades()
    {
        var table = Conversions();

        foreach (var purity in KaratFineness.GoldKarats)
            Assert.Equal(purity.GetFineness(), table[ValuableRef.Gold(purity)]);

        foreach (var purity in KaratFineness.SilverBarKarats)
            Assert.Equal(purity.GetFineness(), table[ValuableRef.SilverBar(purity)]);

        // Unbarcoded jewellery, at its hallmark in full: a kilo of new 18 ayar goods is 750 g of has,
        // not the tenant's price for old gold.
        foreach (var purity in KaratFineness.AlloyedGoldKarats)
            Assert.Equal(purity.GetFineness(), table[ValuableRef.GoldJewelry(purity)]);
    }

    /// <summary>
    /// <b>Gold is counted at its own karat's çarpan, the silver bar at its own.</b> Gram altın is the 24K row of
    /// the gold sheet — there is no second figure for it — and the silver bar, which may be counted over its
    /// hallmark, has its own table.
    /// </summary>
    [Fact]
    public void FineConversions_ReadGoldFromTheGoldSheet_AndTheSilverBarFromItsOwn()
    {
        var table = Conversions(
            gold: new Dictionary<Karat, TenantGoldRate>
            {
                [Karat.Karat22] = new() { Purity = Karat.Karat22, PureFineness = 0.900m },
                [Karat.Karat24] = new() { Purity = Karat.Karat24, PureFineness = 0.990m },
            },
            silverBars: new Dictionary<Karat, TenantSilverBarRate>
            {
                [Karat.Silver999] = new() { Purity = Karat.Silver999, PureFineness = 1.002m },
            }
        );

        Assert.Equal(0.900m, table[ValuableRef.Gold(Karat.Karat22)]);
        Assert.Equal(0.990m, table[ValuableRef.Gold(Karat.Karat24)]);
        Assert.Equal(1.002m, table[ValuableRef.SilverBar(Karat.Silver999)]);
    }

    [Fact]
    public void FineConversions_TakeTheTenantsCoinCarpani_OverTheCatalogs()
    {
        var table = Conversions(
            coins: new Dictionary<int, GoldCoin>
            {
                [7] = new()
                {
                    Id = 7,
                    Code = "CEYREK_YENI",
                    PureGoldGrams = 1.605m,
                },
            },
            coinRates: new Dictionary<int, TenantCoinRate>
            {
                [7] = new() { GoldCoinId = 7, PureGoldGrams = 1.610m },
            }
        );

        Assert.Equal(1.610m, table[ValuableRef.Coin(7)]);
    }

    /// <summary>
    /// A coin the catalog no longer carries is absent rather than zero — the board turns that into an
    /// unvalued leg, which leaves the fiş uncomputed instead of reporting it as carrying no gold.
    /// </summary>
    [Fact]
    public void FineConversions_CarryNoCoinTheCatalogHasRetired()
    {
        var table = Conversions();

        Assert.False(table.ContainsKey(ValuableRef.Coin(7)));
    }

    /// <summary>Cash is a price, not a çarpan — it has no entry here at all.</summary>
    [Fact]
    public void FineConversions_CarryNoCash()
    {
        var table = Conversions();

        Assert.DoesNotContain(table.Keys, key => key.Kind == ValuableKind.Cash);
    }

    /// <summary>A tenant that set nothing quotes has at itself on both sides — no margin nobody chose.</summary>
    [Fact]
    public void PureGoldPayableFineness_FallsBackToTheHasItself_OnBothSides()
    {
        Assert.Equal(1m, ValuationRates.PureGoldPayableFineness(null, ValuationSide.Buy));
        Assert.Equal(1m, ValuationRates.PureGoldPayableFineness(null, ValuationSide.Sell));
    }

    [Fact]
    public void PureGoldPayableFineness_ReadsTheTenantsMilyemPerSide()
    {
        var rate = new TenantPureGoldRate { BuyFineness = 0.995m, SellFineness = 1.005m };

        Assert.Equal(0.995m, ValuationRates.PureGoldPayableFineness(rate, ValuationSide.Buy));
        Assert.Equal(1.005m, ValuationRates.PureGoldPayableFineness(rate, ValuationSide.Sell));
    }

    [Fact]
    public void BarPayableFineness_FallsBackToTheHallmark_OnBothSides()
    {
        // A tenant that set nothing trades a bar at exactly what it is made of — no margin nobody chose.
        Assert.Equal(0.995m, ValuationRates.PayableFineness(Karat.Karat24, null, ValuationSide.Buy));
        Assert.Equal(0.995m, ValuationRates.PayableFineness(Karat.Karat24, null, ValuationSide.Sell));
    }
}
