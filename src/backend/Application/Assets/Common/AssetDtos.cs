using KuyumSmart.Application.Vaults.Common;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Valuables;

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

/// <summary>One of the shop's bank accounts, and what stands in it.</summary>
/// <remarks>
/// <para><b>The account is the unit, not the currency.</b> Money at the bank is reconciled against a
/// statement and a statement is per account, so "Türk Lirası ₺13.242,59" over two accounts answers a
/// question nobody asked — the jeweler wants to know <i>which</i> bank. The drawers keep
/// <see cref="CashBalanceDto"/> because their unit is the opposite: a person opens a çekmece and
/// counts what is in it, and each çekmece already has a card of its own.</para>
///
/// <para><paramref name="VaultId"/> travels so the name can be a link. That is not a convenience: this
/// screen is admin-only, and until it carried one an account's own ledger could be reached from
/// nowhere in the app.</para>
/// </remarks>
/// <param name="Amount">
/// Nought is a real answer and keeps its row. An account nothing has reached yet is not an account the
/// shop does not have, and "the money did not land here" is what somebody holding a statement needs to
/// read.
/// </param>
public sealed record BankBalanceDto(int VaultId, string Name, SettlementUnit Currency, decimal Amount);

/// <summary>What fixed-cost stock cost, in one currency.</summary>
/// <remarks>
/// Its own record rather than <see cref="CashBalanceDto"/>: that one is money sitting in a drawer and
/// this one is what shelf stock was bought for. Sharing a shape would invite adding them.
/// </remarks>
public sealed record StockCostDto(DisplayCurrency Currency, decimal Amount);

/// <summary>
/// Shelf stock priced by the piece rather than by weight — a watch, a strap, a gift item.
/// </summary>
/// <param name="Cost">
/// What it was bought for, <b>one line per currency and never summed across them</b>. Both halves are
/// non-null by validation: <c>PricingMode.FixedCost</c> requires a cost and a currency, so this figure
/// is complete rather than whatever happened to be filled in.
/// </param>
/// <remarks>
/// <para><b>An asset, not an omission.</b> It used to be half of a count that apologised for itself —
/// "bu ürün rakamlara dahil değil" — under a screen headed "Varlıklarım". A watch on the shelf is
/// stock the shop owns; nothing was missing except a place to say so.</para>
///
/// <para><b>The one place a cost appears on this screen, and it is safe here for the reason it is
/// unsafe everywhere else.</b> The labour trap needs a metal figure to subtract a cost from; these
/// pieces hold no metal at all — <see cref="Domain.Products.Product.MetalType"/>,
/// <c>Purity</c> and <c>NetWeight</c> are null for the whole mode — so there is nothing on the screen
/// this could be subtracted from.</para>
/// </remarks>
public sealed record FixedCostStockDto(int ProductCount, IReadOnlyList<StockCostDto> Cost);

/// <summary>What the shelves hold, by hallmark.</summary>
/// <param name="Fixed">
/// Stock priced by the piece. Outside the metal figures because it holds no metal, and stated in full
/// rather than counted as missing.
/// </param>
/// <param name="IncompleteProductCount">
/// Gram-based pieces with no metal, no purity or no weight on file. <b>A data fault, not a category</b>
/// — each one holds real metal the totals above are short by, and the only cure is opening the product
/// and filling the field in. Kept separate from <paramref name="Fixed"/> precisely because that one
/// needs no cure.
/// </param>
public sealed record ShelfAssetsDto(
    decimal PureGoldGrams,
    decimal PureSilverGrams,
    IReadOnlyList<ShelfAssetRowDto> Rows,
    FixedCostStockDto Fixed,
    int IncompleteProductCount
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
/// <item>Any total and <see cref="ShelfAssetsDto.IncompleteProductCount"/>. Those pieces hold real
/// metal and contribute none of it; the count is the honest remainder, not an addend.</item>
/// <item><see cref="FixedCostStockDto.Cost"/> and anything at all. It is money the shop spent, beside
/// metal it holds and cash it has — three substances, and the only sum they permit is the wrong one.
/// Its currencies do not sum with each other either.</item>
/// </list>
/// </remarks>
/// <param name="Bank">
/// Money at the shop's bank accounts, one line per account and kept apart from the drawers' cash.
/// </param>
/// <remarks>
/// <para><b>Apart on the screen, together in the cost.</b> The two share one carrying cost in fine
/// gold — money costs the shop the same wherever it is kept, which is the whole reason an account is
/// a vault — and that shared figure lives on Kasa Pozisyonu. This screen answers a different question:
/// what is where. One of these you can open and count; the other you read off a statement, and folding
/// them would print a "kasadaki para" a morning count can never agree with.</para>
///
/// <para>Empty for anyone with a store: an account stands in no branch, so the narrowing that gives a
/// seller their own drawers drops accounts entirely — which is the visibility the shop asked for.</para>
/// </remarks>
public sealed record AssetsDto(
    int? StoreId,
    decimal PureGoldGrams,
    decimal PureSilverGrams,
    VaultAssetsDto Vault,
    IReadOnlyList<BankBalanceDto> Bank,
    ShelfAssetsDto Shelf
);
