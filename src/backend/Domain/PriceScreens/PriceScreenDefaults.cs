using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Domain.PriceScreens;

/// <summary>What a freshly paired screen shows before anyone edits it.</summary>
/// <remarks>
/// A typical Turkish jeweler's board: has, gram gold, the karats a shop buys and sells by the gram, the
/// coins that change hands daily, silver, and the two notes — which stay off the screen anyway until
/// the shop has accepted the currency notice. The rest of the catalog (eski coins, 8K scrap) is one tap
/// away on the edit screen; a board listing all of it would be unreadable from across the shop.
/// </remarks>
public static class PriceScreenDefaults
{
    private static readonly string[] CommonCoins =
    [
        GoldCoinCatalog.CeyrekYeni,
        GoldCoinCatalog.YarimYeni,
        GoldCoinCatalog.TamYeni,
        GoldCoinCatalog.AtaYeni,
        GoldCoinCatalog.GremseYeni,
        GoldCoinCatalog.Resat,
    ];

    public static List<string> VisibleAssets(IEnumerable<GoldCoin> coins)
    {
        var active = coins.Where(coin => coin.IsActive).ToDictionary(coin => coin.Code, StringComparer.Ordinal);

        return
        [
            PriceScreenLines.PureGoldKey,
            ValuableRef.GoldBar(Karat.Karat24).AssetKey,
            ValuableRef.ScrapGold(Karat.Karat22).AssetKey,
            ValuableRef.ScrapGold(Karat.Karat18).AssetKey,
            ValuableRef.ScrapGold(Karat.Karat14).AssetKey,
            .. CommonCoins.Where(active.ContainsKey).Select(code => ValuableRef.Coin(active[code].Id).AssetKey),
            ValuableRef.SilverBar(Karat.Silver999).AssetKey,
            ValuableRef.Cash(SettlementUnit.USD).AssetKey,
            ValuableRef.Cash(SettlementUnit.EUR).AssetKey,
        ];
    }
}
