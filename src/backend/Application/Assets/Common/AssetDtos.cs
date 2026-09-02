using KuyumSmart.Application.Vaults.Common;
using KuyumSmart.Domain.Products;

namespace KuyumSmart.Application.Assets.Common;

/// <summary>One valuable a drawer is holding, as the physical stock screen lists it.</summary>
/// <param name="Quantity">Grams for metal, pieces for coins, money for cash — its own unit.</param>
public sealed record VaultAssetRowDto(
    ValuableRefDto Asset,
    decimal Quantity,
    decimal PureGoldGrams,
    decimal PureSilverGrams
);

/// <summary>One hallmark's worth of stock on the shelves.</summary>
/// <remarks>
/// <b>A different shape from a drawer row on purpose.</b> A drawer holds a <i>valuable</i> — this
/// hurda, those çeyrek — and the shelf holds <i>pieces at a hallmark</i>. One record with half its
/// fields null on either side would be two different things forced into one shape, which is the
/// mistake this whole screen exists to undo.
/// </remarks>
public sealed record ShelfAssetRowDto(
    MetalType Metal,
    Karat Purity,
    int ProductCount,
    decimal NetWeightGrams,
    decimal PureGoldGrams,
    decimal PureSilverGrams
);

/// <summary>What the drawers physically hold, plus what is walking between two of them.</summary>
/// <param name="Cash">
/// Money, in its own currencies, never summed with the metal above it and never across currencies.
/// It lives on this side because only a drawer holds money — a shelf does not.
/// </param>
/// <param name="InTransit">
/// Pending transfers: metal that left one drawer and has not been accepted into the next.
///
/// <para><b>In the totals but on its own rows, and both halves of that matter.</b> It is in the totals
/// because the shop owns it — a transfer is an envelope somebody is carrying across the shop, not a
/// sale. It is on its own rows because it is in no drawer: folded into the matching drawer row, the
/// screen would print 25 gr where the çekmece card prints 20 and neither would be wrong.</para>
///
/// <para>Empty far more often than not, and the screen draws nothing for it then — the same rule that
/// keeps a drawer with no rails off the takings block.</para>
/// </param>
public sealed record VaultAssetsDto(
    decimal PureGoldGrams,
    decimal PureSilverGrams,
    IReadOnlyList<CashBalanceDto> Cash,
    IReadOnlyList<VaultAssetRowDto> Rows,
    IReadOnlyList<VaultAssetRowDto> InTransit
);

/// <summary>What the shelves hold, by hallmark.</summary>
/// <param name="UncountedProductCount">
/// Active pieces that reach no row: a fixed-cost watch, or a gram-based piece with no purity, no
/// metal or no weight on file. <b>Counted rather than dropped</b> — every total here is short by
/// whatever they hold, and nothing else on the screen would say so.
/// </param>
public sealed record ShelfAssetsDto(
    decimal PureGoldGrams,
    decimal PureSilverGrams,
    IReadOnlyList<ShelfAssetRowDto> Rows,
    int UncountedProductCount,
    int TotalProductCount
);

/// <summary>
/// Everything the shop physically holds: the drawers and the shelves, on the scales metal is actually
/// measured on.
/// </summary>
/// <param name="PureGoldGrams">
/// The drawers' fine gold plus the shelves'. <b>The one figure this screen exists to print</b> — a
/// jeweler asked "dükkânda toplam kaç gram altınım var" and no screen in the app could answer it: the
/// position counted only the drawers and the dashboard only the shelves.
/// </param>
/// <remarks>
/// <para><b>There is no cost anywhere on this contract, and that is the design.</b> A piece's cost in
/// has carries its işçilik and the metal inside it does not — the ring in the fixture cost 5,131 has
/// and holds 4,626. Subtracting one from the other on a shelf row prints a permanent loss equal to the
/// shop's own labour, on every piece it has ever made. Cost lives on the position screen, where both
/// sides of every subtraction are metal.</para>
///
/// <para><b>What must never be summed</b>, in the order somebody will be tempted to:</para>
/// <list type="bullet">
/// <item>The position's <c>MarketPureGold</c> and this screen's shelf metal. That total values
/// <i>cash</i> at today's gold price, so the sum would be part gold and part money-dressed-as-gold
/// under a heading reading "elimdeki altın" — grams a jeweler would go looking for and find as
/// banknotes. The drawer half here comes from a metal-only fold where cash contributes zero by
/// construction.</item>
/// <item>Shelf cost and drawer cost. Arithmetically both are "has the shop paid", which is what makes
/// it tempting; printing it invites <c>toplam değer − toplam maliyet</c>, which is the labour trap at
/// shop scale.</item>
/// <item>Gold grams and silver grams. Lira and grams. Lira and dollars.</item>
/// <item>Any total and <see cref="ShelfAssetsDto.UncountedProductCount"/>. Those pieces hold real
/// metal and contribute none of it; the count is the honest remainder, not an addend.</item>
/// </list>
/// </remarks>
public sealed record AssetsDto(
    int? StoreId,
    decimal PureGoldGrams,
    decimal PureSilverGrams,
    VaultAssetsDto Vault,
    ShelfAssetsDto Shelf
);
