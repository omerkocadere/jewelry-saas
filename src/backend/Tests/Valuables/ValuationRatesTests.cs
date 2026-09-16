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
}
