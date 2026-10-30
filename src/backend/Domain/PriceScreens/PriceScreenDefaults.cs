using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Domain.PriceScreens;

/// <summary>What a freshly paired screen shows before anyone edits it.</summary>
/// <remarks>
/// A typical Turkish jeweler's board: has, gram altın, 22 and 14 ayar, every coin a board carries, silver, and
/// the two notes — which stay off the screen anyway until the tenant has accepted the currency notice. The rest of
/// the catalog (the other karats) is one tick away on the edit screen; a board listing all of it would be
/// unreadable from across the tenant.
///
/// This is also the tenant's own board in the app (<c>/live-prices</c>): what a new TV would show, so the two
/// can never disagree about what "the tenant's prices" are.
/// </remarks>
public static class PriceScreenDefaults
{
    public static List<string> VisibleAssets(IEnumerable<GoldCoin> coins) =>
        [
            PriceScreenLines.PureGoldKey,
            .. PriceScreenLines.DefaultGoldKarats.OrderDescending().Select(karat => ValuableRef.Gold(karat).AssetKey),
            .. coins
                .Where(coin => coin.IsActive && !PriceScreenLines.CoinsOffTheBoard.Contains(coin.Code))
                .OrderBy(coin => coin.DisplayOrder)
                .Select(coin => ValuableRef.Coin(coin.Id).AssetKey),
            ValuableRef.SilverBar(Karat.Silver999).AssetKey,
            ValuableRef.Cash(SettlementUnit.USD).AssetKey,
            ValuableRef.Cash(SettlementUnit.EUR).AssetKey,
        ];
}
