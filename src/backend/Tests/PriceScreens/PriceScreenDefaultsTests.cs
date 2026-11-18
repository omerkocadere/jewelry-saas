using KuyumSmart.Domain.PriceScreens;
using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Tests.PriceScreens;

public class PriceScreenDefaultsTests
{
    private static GoldCoin Coin(int id, string code, bool active = true) =>
        new()
        {
            Id = id,
            Code = code,
            IsActive = active,
            PureGoldGrams = 1m,
        };

    [Fact]
    public void ANewScreen_ShowsGramAltin_TwentyTwoAndFourteenAyar_Silver_AndBothNotes()
    {
        var assets = PriceScreenDefaults.VisibleAssets([]);

        Assert.Contains(ValuableRef.Gold(Karat.Karat24).AssetKey, assets);
        Assert.Contains(ValuableRef.Gold(Karat.Karat22).AssetKey, assets);
        Assert.Contains(ValuableRef.Gold(Karat.Karat14).AssetKey, assets);
        Assert.Contains(ValuableRef.SilverBar(Karat.Silver999).AssetKey, assets);
        Assert.Contains(ValuableRef.Cash(SettlementUnit.USD).AssetKey, assets);
        Assert.Contains(ValuableRef.Cash(SettlementUnit.EUR).AssetKey, assets);
    }

    /// <summary>The other karats are priced at the counter and one tick away on a TV — never a default.</summary>
    [Fact]
    public void ANewScreen_LeavesTheOtherKaratsToATick()
    {
        var assets = PriceScreenDefaults.VisibleAssets([]);

        foreach (
            var karat in KaratFineness.GoldKarats.Where(karat => !PriceScreenLines.DefaultGoldKarats.Contains(karat))
        )
            Assert.DoesNotContain(ValuableRef.Gold(karat).AssetKey, assets);
    }

    /// <summary>A kuyumcu's board heads with has, so a new screen does too.</summary>
    [Fact]
    public void ANewScreen_HeadsWithHas()
    {
        var assets = PriceScreenDefaults.VisibleAssets([]);

        Assert.Equal(PriceScreenLines.PureGoldKey, assets[0]);
    }

    /// <summary>
    /// Every coin a board carries, eski and yeni — the tenant switches off the ones it does not want, rather
    /// than finding half of them missing. Reşat and Hamit are not on a board at all, and a retired coin is
    /// nobody's to show.
    /// </summary>
    [Fact]
    public void ANewScreen_ShowsEveryCoinABoardCarries_AndOnlyActiveOnes()
    {
        var assets = PriceScreenDefaults.VisibleAssets([
            Coin(1, GoldCoinCatalog.CeyrekYeni),
            Coin(2, GoldCoinCatalog.CeyrekEski),
            Coin(3, GoldCoinCatalog.BesibirlikYeni, active: false),
            Coin(4, GoldCoinCatalog.Resat),
            Coin(5, GoldCoinCatalog.Hamit),
        ]);

        Assert.Contains(ValuableRef.Coin(1).AssetKey, assets);
        Assert.Contains(ValuableRef.Coin(2).AssetKey, assets);
        Assert.DoesNotContain(ValuableRef.Coin(3).AssetKey, assets);
        Assert.DoesNotContain(ValuableRef.Coin(4).AssetKey, assets);
        Assert.DoesNotContain(ValuableRef.Coin(5).AssetKey, assets);
    }
}
