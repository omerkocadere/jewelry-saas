using KuyumSmart.Domain.PriceScreens;
using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Tests.PriceScreens;

public class PriceScreenDefaultsTests
{
    private static GoldCoin Coin(int id, string code, bool active = true) =>
        new() { Id = id, Code = code, IsActive = active, PureGoldGrams = 1m };

    [Fact]
    public void ANewScreen_ShowsGramGold_TheCommonKarats_Silver_AndBothNotes()
    {
        var assets = PriceScreenDefaults.VisibleAssets([]);

        Assert.Contains(ValuableRef.GoldBar(Karat.Karat24).AssetKey, assets);
        Assert.Contains(ValuableRef.ScrapGold(Karat.Karat22).AssetKey, assets);
        Assert.Contains(ValuableRef.ScrapGold(Karat.Karat14).AssetKey, assets);
        Assert.Contains(ValuableRef.SilverBar(Karat.Silver999).AssetKey, assets);
        Assert.Contains(ValuableRef.Cash(SettlementUnit.USD).AssetKey, assets);
        Assert.Contains(ValuableRef.Cash(SettlementUnit.EUR).AssetKey, assets);
    }

    /// <summary>A kuyumcu's board heads with has, so a new screen does too.</summary>
    [Fact]
    public void ANewScreen_HeadsWithHas()
    {
        var assets = PriceScreenDefaults.VisibleAssets([]);

        Assert.Equal(PriceScreenLines.PureGoldKey, assets[0]);
    }

    [Fact]
    public void ANewScreen_ShowsTheCoinsThatChangeHandsDaily_AndOnlyActiveOnes()
    {
        var assets = PriceScreenDefaults.VisibleAssets(
            [
                Coin(1, GoldCoinCatalog.CeyrekYeni),
                Coin(2, GoldCoinCatalog.CeyrekEski),
                Coin(3, GoldCoinCatalog.Resat, active: false),
            ]
        );

        Assert.Contains(ValuableRef.Coin(1).AssetKey, assets);
        Assert.DoesNotContain(ValuableRef.Coin(2).AssetKey, assets);
        Assert.DoesNotContain(ValuableRef.Coin(3).AssetKey, assets);
    }
}
