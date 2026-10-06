using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Tests.Valuables;

/// <summary>
/// Pins how a tenant's own buying and selling rates are resolved, and what happens when it has none.
/// </summary>
/// <remarks>
/// A shop that has not configured its rates must still be able to take scrap over the counter. The
/// safe default is the hallmark itself: it prices the metal at exactly what it is, so the shop makes
/// no margin but never accidentally buys at a loss. Silently inventing a margin would be worse —
/// a jeweler would find the shop paying less than agreed, with nothing on screen saying why.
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
        var rate = new TenantScrapRate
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
        var rate = new TenantScrapRate
        {
            Purity = Karat.Karat22,
            BuyFineness = 0.890m,
            SellFineness = 0.925m,
        };

        Assert.Equal(0.925m, ValuationRates.PayableFineness(Karat.Karat22, rate, ValuationSide.Sell));
    }

    [Fact]
    public void PayableFineness_ForScrap_AppliesTheTenantsSpread()
    {
        var scrapSpread = new TenantScrapRate
        {
            Purity = Karat.Karat22,
            BuyFineness = 0.890m,
            SellFineness = 0.925m,
        };

        Assert.Equal(
            0.890m,
            ValuationRates.PayableFinenessFor(ValuableRef.ScrapGold(Karat.Karat22), scrapSpread, ValuationSide.Buy)
        );
    }

    [Fact]
    public void PureFineness_FallsBackToTheHallmark_WhenTheTenantHasNoRate()
    {
        // The has milyem a fiş measures its profit against. At the hallmark, a purchase paid for at the
        // hallmark earns exactly nothing — which is the honest answer for a shop that configured nothing.
        var defaults = ValuationRates.DefaultScrapRates().ToList();

        Assert.All(defaults, r => Assert.Equal(r.Purity.GetFineness(), r.PureFineness));
    }

    [Fact]
    public void DefaultRates_ForATenant_MirrorTheHallmarkOnAllThreeFigures()
    {
        // What a new tenant starts with: every gold karat present, no margin baked in, ready to edit.
        var defaults = ValuationRates.DefaultScrapRates().ToList();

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
        var covered = ValuationRates.DefaultScrapRates().Select(r => r.Purity).ToHashSet();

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
        IReadOnlyDictionary<Karat, TenantScrapRate>? scrap = null,
        IReadOnlyDictionary<Karat, TenantBarRate>? bars = null,
        IReadOnlyDictionary<int, GoldCoin>? coins = null,
        IReadOnlyDictionary<int, TenantCoinRate>? coinRates = null
    ) =>
        ValuationRates.FineConversions(
            scrap ?? new Dictionary<Karat, TenantScrapRate>(),
            bars ?? new Dictionary<Karat, TenantBarRate>(),
            coins ?? new Dictionary<int, GoldCoin>(),
            coinRates ?? new Dictionary<int, TenantCoinRate>()
        );

    // ── Bullion's own çarpan ──────────────────────────────────────────────────

    [Fact]
    public void BarPureFineness_FallsBackToTheHallmark_WhenTheTenantHasNoRate()
    {
        Assert.Equal(KaratFineness.Karat22Fineness, ValuationRates.BarPureFineness(Karat.Karat22, rate: null));
    }

    [Fact]
    public void BarPureFineness_UsesTheTenantsCarpan()
    {
        var rate = new TenantBarRate { Purity = Karat.Karat24, PureFineness = 1.002m };

        Assert.Equal(1.002m, ValuationRates.BarPureFineness(Karat.Karat24, rate));
    }

    [Fact]
    public void DefaultBarRates_CoverEveryHallmarkABarIsQuotedAt_AndNothingElse()
    {
        var covered = ValuationRates.DefaultBarRates().Select(r => r.Purity).ToHashSet();

        Assert.Equal(KaratFineness.GoldBarKarats.Concat(KaratFineness.SilverBarKarats).ToHashSet(), covered);
        Assert.All(ValuationRates.DefaultBarRates(), r => Assert.Equal(r.Purity.GetFineness(), r.PureFineness));
    }

    // ── The whole table ───────────────────────────────────────────────────────

    /// <summary>
    /// <b>Every fallback is spent here</b>, so a board answers for a hallmark the shop has never
    /// touched and an absent key means "nothing can speak for this" rather than "not configured yet".
    /// </summary>
    [Fact]
    public void FineConversions_CoverEveryHallmarkTheMarketTrades()
    {
        var table = Conversions();

        foreach (var purity in KaratFineness.GoldKarats)
            Assert.Equal(purity.GetFineness(), table[ValuableRef.ScrapGold(purity)]);

        foreach (var purity in KaratFineness.GoldBarKarats)
            Assert.Equal(purity.GetFineness(), table[ValuableRef.GoldBar(purity)]);

        foreach (var purity in KaratFineness.SilverBarKarats)
            Assert.Equal(purity.GetFineness(), table[ValuableRef.SilverBar(purity)]);

        // Unbarcoded jewellery, at its hallmark in full: a kilo of new 18 ayar goods is 750 g of has,
        // not the shop's price for old gold.
        foreach (var purity in KaratFineness.GoldKarats)
            Assert.Equal(purity.GetFineness(), table[ValuableRef.GoldJewelry(purity)]);
    }

    /// <summary>
    /// <b>Scrap and a bar at the same hallmark are two valuables with two çarpanları.</b> Hurda at 22K
    /// is bought under its mark to be refined; a certified 22K bar is resaleable as it stands. One
    /// figure for both is what left the bar with none of its own.
    /// </summary>
    [Fact]
    public void FineConversions_KeepScrapAndBullionApart_AtTheSameHallmark()
    {
        var table = Conversions(
            scrap: new Dictionary<Karat, TenantScrapRate>
            {
                [Karat.Karat22] = new() { Purity = Karat.Karat22, PureFineness = 0.900m },
            },
            bars: new Dictionary<Karat, TenantBarRate>
            {
                [Karat.Karat22] = new() { Purity = Karat.Karat22, PureFineness = 0.920m },
            }
        );

        Assert.Equal(0.900m, table[ValuableRef.ScrapGold(Karat.Karat22)]);
        Assert.Equal(0.920m, table[ValuableRef.GoldBar(Karat.Karat22)]);
    }

    [Fact]
    public void FineConversions_TakeTheShopsCoinCarpani_OverTheCatalogs()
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
            coinRates: new Dictionary<int, TenantCoinRate> { [7] = new() { GoldCoinId = 7, PureGoldGrams = 1.610m } }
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

    [Fact]
    public void BarPayableFineness_ReadsTheShopsMilyemPerSide()
    {
        var rate = new TenantBarRate
        {
            Purity = Karat.Karat24,
            BuyFineness = 0.990m,
            SellFineness = 1.005m,
            PureFineness = 1.002m,
        };

        Assert.Equal(0.990m, ValuationRates.BarPayableFineness(Karat.Karat24, rate, ValuationSide.Buy));
        Assert.Equal(1.005m, ValuationRates.BarPayableFineness(Karat.Karat24, rate, ValuationSide.Sell));
    }

    /// <summary>A shop that set nothing quotes has at itself on both sides — no margin nobody chose.</summary>
    [Fact]
    public void PureGoldPayableFineness_FallsBackToTheHasItself_OnBothSides()
    {
        Assert.Equal(1m, ValuationRates.PureGoldPayableFineness(null, ValuationSide.Buy));
        Assert.Equal(1m, ValuationRates.PureGoldPayableFineness(null, ValuationSide.Sell));
    }

    [Fact]
    public void PureGoldPayableFineness_ReadsTheShopsMilyemPerSide()
    {
        var rate = new TenantPureGoldRate { BuyFineness = 0.995m, SellFineness = 1.005m };

        Assert.Equal(0.995m, ValuationRates.PureGoldPayableFineness(rate, ValuationSide.Buy));
        Assert.Equal(1.005m, ValuationRates.PureGoldPayableFineness(rate, ValuationSide.Sell));
    }

    [Fact]
    public void BarPayableFineness_FallsBackToTheHallmark_OnBothSides()
    {
        // A shop that set nothing trades a bar at exactly what it is made of — no margin nobody chose.
        Assert.Equal(0.995m, ValuationRates.BarPayableFineness(Karat.Karat24, null, ValuationSide.Buy));
        Assert.Equal(0.995m, ValuationRates.BarPayableFineness(Karat.Karat24, null, ValuationSide.Sell));
    }
}
