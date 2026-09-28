using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Application.Valuables.Common;

/// <summary>One thing a board can quote, and the coin's code when it is a coin.</summary>
/// <param name="CoinCode">The catalog code (<c>CEYREK_YENI</c>) a screen with no session names the coin by.</param>
internal sealed record PriceBoardEntry(ValuableRef Asset, string? CoinCode);

/// <summary>
/// Everything a board can quote: the money that can be valued in has, the coins the shop still trades,
/// and each metal at the hallmarks it exists at.
/// </summary>
/// <remarks>
/// <para><b>One list, two boards.</b> The counter's tiles and a shop's price screen read the same
/// catalog, so a valuable cannot be quotable on one and missing from the other.</para>
///
/// <para><b>In a board's order:</b> notes, coins by their catalog order, then bullion, scrap and silver,
/// gold from the highest karat down — how a jeweler's board reads top to bottom. The hallmark sets are
/// frozen sets with no order of their own, so the order is stated here.</para>
/// </remarks>
internal sealed class PriceBoardCatalog(IGoldCoinCatalog coinCatalog)
{
    public async Task<IReadOnlyList<PriceBoardEntry>> AllAsync(CancellationToken cancellationToken)
    {
        var coins = (await coinCatalog.AllAsync(cancellationToken))
            .Values.Where(coin => coin.IsActive)
            .OrderBy(coin => coin.DisplayOrder)
            .Select(coin => new PriceBoardEntry(ValuableRef.Coin(coin.Id), coin.Code));

        var cash = Enum.GetValues<SettlementUnit>()
            .Where(unit => unit.IsCurrency() && unit.CanBeValuedInHas())
            .Select(unit => new PriceBoardEntry(ValuableRef.Cash(unit), CoinCode: null));

        return
        [
            .. cash,
            .. coins,
            .. Metal(KaratFineness.GoldBarKarats.OrderDescending(), ValuableRef.GoldBar),
            .. Metal(KaratFineness.GoldKarats.OrderDescending(), ValuableRef.ScrapGold),
            .. Metal(KaratFineness.SilverBarKarats.OrderDescending(), ValuableRef.SilverBar),
        ];
    }

    private static IEnumerable<PriceBoardEntry> Metal(IEnumerable<Karat> purities, Func<Karat, ValuableRef> asset) =>
        purities.Select(purity => new PriceBoardEntry(asset(purity), CoinCode: null));
}
