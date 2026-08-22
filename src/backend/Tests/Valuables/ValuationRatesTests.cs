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
    public void PayableFineness_ForBullion_IgnoresTheTenantsScrapSpread()
    {
        var scrapSpread = new TenantScrapRate
        {
            Purity = Karat.Karat24,
            BuyFineness = 0.890m,
            SellFineness = 0.999m,
        };

        // A stamped bar is assayed — it is bought and sold at its hallmark. Applying the scrap milyem
        // to it would underpay the customer by the shop's entire margin on metal it never had to
        // assess.
        Assert.Equal(
            KaratFineness.Karat24Fineness,
            ValuationRates.PayableFinenessFor(ValuableRef.GoldBar(Karat.Karat24), scrapSpread, ValuationSide.Buy)
        );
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
    public void PayableFineness_ForSilverScrap_AppliesTheTenantsSpread()
    {
        var scrapSpread = new TenantScrapRate
        {
            Purity = Karat.Silver925,
            BuyFineness = 0.880m,
            SellFineness = 0.925m,
        };

        Assert.Equal(
            0.880m,
            ValuationRates.PayableFinenessFor(
                ValuableRef.ScrapSilver(Karat.Silver925),
                scrapSpread,
                ValuationSide.Buy
            )
        );
    }

    [Fact]
    public void PremiumPercent_IsZero_WhenTheTenantHasNoPremium()
    {
        // No premium configured means the coin trades at melt — priced at exactly the gold in it.
        Assert.Equal(0m, ValuationRates.PremiumPercent(premium: null, ValuationSide.Buy));
    }

    [Fact]
    public void PremiumPercent_PicksTheSide()
    {
        var premium = new TenantCoinPremium { BuyPremiumPercent = -2m, SellPremiumPercent = 4m };

        Assert.Equal(-2m, ValuationRates.PremiumPercent(premium, ValuationSide.Buy));
        Assert.Equal(4m, ValuationRates.PremiumPercent(premium, ValuationSide.Sell));
    }

    [Fact]
    public void DefaultRates_ForATenant_MirrorTheHallmarkOnBothSides()
    {
        // What a new tenant starts with: every karat present, no margin baked in, ready to edit.
        var defaults = ValuationRates.DefaultScrapRates().ToList();

        Assert.Equal(KaratFineness.GoldKarats.Count + KaratFineness.SilverKarats.Count, defaults.Count);
        Assert.All(
            defaults,
            r =>
            {
                Assert.Equal(r.Purity.GetFineness(), r.BuyFineness);
                Assert.Equal(r.Purity.GetFineness(), r.SellFineness);
            }
        );
    }

    [Fact]
    public void DefaultRates_CoverEveryPurityAProductCanHave()
    {
        var covered = ValuationRates.DefaultScrapRates().Select(r => r.Purity).ToHashSet();

        Assert.Equal(Enum.GetValues<Karat>().ToHashSet(), covered);
    }
}
