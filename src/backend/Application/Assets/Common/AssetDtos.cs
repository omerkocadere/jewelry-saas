using KuyumSmart.Application.Vaults.Common;
using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Application.Assets.Common;

/// <summary>One valuable a drawer is holding, as the stock screen lists it.</summary>
/// <param name="Quantity">Grams for metal, pieces for coins — its own unit. Cash is never a row.</param>
/// <param name="Metal">The register the valuable is made of, and so the one its has is counted in.</param>
/// <param name="FineGrams">
/// What the tenant counts this row at in <paramref name="Metal"/> — the tenant's has çarpanı for a coin, its
/// has milyemi for hurda, the hallmark for a bar (<c>FineValuation.Of</c>, on the same board a fiş uses).
/// Nought for a coin the catalog no longer carries, as the drawer total counts it.
/// </param>
public sealed record VaultAssetRowDto(ValuableRefDto Asset, decimal Quantity, FineMetal Metal, decimal FineGrams);

/// <summary>One hallmark's worth of stock on the shelves.</summary>
/// <remarks>
/// <b>A different shape from a drawer row on purpose.</b> A drawer holds a <i>valuable</i> — this
/// hurda, those çeyrek — and the shelf holds <i>pieces at a hallmark</i>. One record with half its
/// fields null on either side would be two different things forced into one shape, which is the
/// mistake this whole screen exists to undo.
/// </remarks>
/// <param name="FineCostGrams">
/// Has these pieces count for in their own <paramref name="Metal"/> — <c>net gram × (milyem + işçilik)</c>,
/// summed by <c>StockValuation</c>, which is what a fiş counts them at. <c>null</c> means one thing only:
/// the caller may not read what the tenant paid (see <see cref="ShelfAssetsDto.FineCostGoldGrams"/>). A
/// group nothing could value reads nought and is counted in <see cref="ShelfAssetsDto.IncompleteProductCount"/>.
/// </param>
/// <param name="NetWeightGrams">
/// What the scale read, summed. Physics, so no labour in it and visible to every role — and it is not a
/// way back to the figure above: işçilik varies piece by piece and no weight divulges it.
/// </param>
public sealed record ShelfAssetRowDto(
    MetalType Metal,
    Karat Purity,
    int ProductCount,
    decimal NetWeightGrams,
    decimal? FineCostGrams
);

/// <summary>Cash of one currency, summed over the drawers.</summary>
/// <param name="FineGoldGrams">
/// What it counts for in has altın at today's rate — the figure the Kasa card prints beside the same
/// money. <b>Beside the amount, never inside a metal total</b> — see <see cref="MoneyInGoldDto"/>.
/// <c>null</c> when nothing can say: sterling, or a currency the feed is silent on today.
/// </param>
public sealed record CashBalanceDto(SettlementUnit Currency, decimal Amount, decimal? FineGoldGrams);

/// <summary>What the drawers physically hold, plus what is walking between two of them.</summary>
/// <param name="Cash">
/// Money, in its own currencies, never summed with the metal above it and never across currencies.
/// It lives on this side because only a drawer holds money — a shelf does not.
/// </param>
/// <param name="InTransit">
/// Pending transfers: metal that left one drawer and has not been accepted into the next.
///
/// <para><b>In the totals but on its own rows, and both halves of that matter.</b> It is in the totals
/// because the tenant owns it — a transfer is an envelope somebody is carrying from one drawer to the next, not
/// a sale. It is on its own rows because it is in no drawer: folded into the matching drawer row, the
/// screen would print 25 gr where the çekmece card prints 20 and neither would be wrong.</para>
///
/// <para>Empty far more often than not, and the screen draws nothing for it then — the same rule that
/// keeps a drawer with no rails off the takings block.</para>
/// </param>
/// <param name="FineGoldGrams">
/// Has altın in the drawers, at the tenant's own çarpan and milyem — the figure a fiş counts the same
/// valuables at (<see cref="VaultHoldings.Of"/>). <b>Visible to every role</b>, and it stays visible
/// through the confidentiality gate: hurda, sarrafiye, külçe and cash carry no işçilik, so there is no
/// cost in here to withhold — which is also why this figure may be added to the shelf's has.
/// </param>
/// <param name="IsFineGoldComplete">
/// Whether every gold row held or in transit could be valued — see
/// <see cref="VaultHoldings.IsFineGoldComplete"/>. The Kasa card reports the same thing.
/// </param>
/// <param name="IsFineSilverComplete"><inheritdoc cref="IsFineGoldComplete"/></param>
/// <param name="InTransitCash">
/// Money in a pending transfer — the cash half of <paramref name="InTransit"/>, one line per currency, on
/// lines of its own for the same reason. The tenant owns it as surely as the metal beside it, so it is part
/// of <see cref="MoneyInGoldDto.VaultFineGoldGrams"/>; left out, ₺70.000 walked from a çekmece to the
/// store kasa vanished from the money card until someone accepted it.
/// </param>
public sealed record VaultAssetsDto(
    decimal FineGoldGrams,
    decimal FineSilverGrams,
    bool IsFineGoldComplete,
    bool IsFineSilverComplete,
    IReadOnlyList<CashBalanceDto> Cash,
    IReadOnlyList<VaultAssetRowDto> Rows,
    IReadOnlyList<VaultAssetRowDto> InTransit,
    IReadOnlyList<CashBalanceDto> InTransitCash
);

/// <summary>One of the tenant's bank accounts, and what stands in it.</summary>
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
/// tenant does not have, and "the money did not land here" is what somebody holding a statement needs to
/// read.
/// </param>
/// <param name="FineGoldGrams"><inheritdoc cref="CashBalanceDto.FineGoldGrams"/></param>
public sealed record BankBalanceDto(
    int VaultId,
    string Name,
    SettlementUnit Currency,
    decimal Amount,
    decimal? FineGoldGrams
);

/// <summary>
/// What the tenant's money — the drawers' cash and the bank's — counts for in has altın at today's rate.
/// </summary>
/// <remarks>
/// <para><b>A valuation of the money card, and nothing more.</b> A jeweler reads their money in has as
/// readily as in lira, and until this existed Varlıklarım was the one screen that would not say it — the
/// Kasa card always has. It is printed on the money card, over the lines it adds up, and <b>never
/// joins <see cref="AssetsDto.FineGoldGrams"/></b>: that heading reads "elimdeki altın", and money
/// counted into it would be grams a jeweler goes looking for and finds as banknotes. The tenant's ruling
/// (2026-09-26) was the has beside the money, and the gold figure left alone.</para>
///
/// <para><b>The sum of the lines as printed</b>, each already rounded, so the figure over the card is
/// exactly what a jeweler adding its lines by hand arrives at — the Kasa card's rule for the same
/// money.</para>
/// </remarks>
/// <param name="FineGoldGrams">The drawers' and the bank's parts together.</param>
/// <param name="VaultFineGoldGrams">
/// The drawers' cash and the cash walking between two of them, in has — the Kasada part, measured the way
/// that card measures its metal.
/// </param>
/// <param name="BankFineGoldGrams">The bank accounts' money, in has — the part read off a statement.</param>
/// <param name="IsComplete">
/// Whether every line could be valued. False when one reads "kur yok"; the total then leaves it out,
/// and the card has to say so rather than present a short figure as the whole.
/// </param>
/// <param name="Rates">
/// The has altın rate each valued currency was divided by — one per currency holding money, none for a
/// currency nothing on the card holds. Moves between two refreshes, which is why the card prints it.
/// </param>
public sealed record MoneyInGoldDto(
    decimal FineGoldGrams,
    decimal VaultFineGoldGrams,
    decimal BankFineGoldGrams,
    bool IsComplete,
    IReadOnlyList<PureGoldRateQuoteDto> Rates
);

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
///
/// <para><b>Empty for a caller who may not read what the tenant paid.</b> It is literally a cost, so it
/// leaves with the shelf's has — see <see cref="ShelfAssetsDto.FineCostGoldGrams"/>. The piece count
/// stays: a watch on the shelf is stock whoever is looking.</para>
/// </param>
/// <remarks>
/// <para><b>An asset, not an omission.</b> It used to be half of a count that apologised for itself —
/// "bu ürün rakamlara dahil değil" — under a screen headed "Varlıklarım". A watch on the shelf is
/// stock the tenant owns; nothing was missing except a place to say so.</para>
///
/// <para><b>The one place a cost appears on this screen, and it is safe here for the reason it is
/// unsafe everywhere else.</b> The labour trap needs a metal figure to subtract a cost from; these
/// pieces hold no metal at all — <see cref="Domain.Products.Product.MetalType"/>,
/// <c>Purity</c> and <c>NetWeight</c> are null for the whole mode — so there is nothing on the screen
/// this could be subtracted from.</para>
/// </remarks>
public sealed record FixedCostStockDto(int ProductCount, IReadOnlyList<StockCostDto> Cost);

/// <summary>What the shelves hold, by hallmark.</summary>
/// <param name="FineCostGoldGrams">
/// Has altın on the shelves: each piece's <c>net gram × (milyem + işçilik)</c>, which is what a fiş
/// counts it at and what the dashboard counts the same case at. <b>One has, on every screen</b> — this
/// used to be the physical metal, some 30-40% lower, printed under the identical heading.
///
/// <para><b><c>null</c> means withheld, never nought.</b> The figure spends each piece's işçilik, and
/// işçilik beside a purity and a weight <i>is</i> the cost (<c>ProductConfidentiality</c>), so a caller
/// without <c>CanSeeProductCost</c> — the seller at the counter — gets <c>null</c> here, on every row,
/// and on <see cref="AssetsDto.FineGoldGrams"/>, which contains it. The drawer half stays whole for
/// them: its valuables carry no labour, so nothing there is a cost.</para>
/// </param>
/// <param name="FineCostSilverGrams"><inheritdoc cref="FineCostGoldGrams"/></param>
/// <param name="Fixed">
/// Stock priced by the piece. Outside the metal figures because it holds no metal, and stated in full
/// rather than counted as missing.
/// </param>
/// <param name="IncompleteProductCount">
/// Gram-based pieces with a field missing — no metal, no purity, no weight, or no işçilik. <b>A data
/// fault, not a category</b>: each one holds real metal the has above is short by, and the only cure is
/// opening the product and filling the field in. Kept separate from <paramref name="Fixed"/> precisely
/// because that one needs no cure.
///
/// <para><b>Never an addend, and it overlaps the rows above.</b> A piece whose only gap is its işçilik
/// still has a hallmark and a weight, so it keeps its place in its row's count and grams and contributes
/// no has — the same arrangement <c>TenantReportDto.TotalIncompleteProducts</c> has, and it is what lets
/// the screen show every gram the tenant holds while summing only the has it can stand behind.</para>
/// </param>
public sealed record ShelfAssetsDto(
    decimal? FineCostGoldGrams,
    decimal? FineCostSilverGrams,
    IReadOnlyList<ShelfAssetRowDto> Rows,
    FixedCostStockDto Fixed,
    int IncompleteProductCount
);

/// <summary>
/// Everything the tenant holds, in the has a fiş would count it at: the drawers and the shelves.
/// </summary>
/// <param name="FineGoldGrams">
/// The drawers' fine gold plus the shelves' has. <b>The one figure this screen exists to print</b> — a
/// jeweler asked "mağazada toplam kaç gram altınım var" and no screen in the app could answer it: the
/// Kasa screens count only the drawers and the dashboard only the shelves.
///
/// <para><b>One has, both halves, one board.</b> A drawer's valuables are counted at the tenant's own has
/// çarpanı and has milyemi, exactly as a fiş counts them (<see cref="VaultHoldings.Of"/>); a shelf piece is
/// counted at its net gram × (milyem + işçilik) (<see cref="ShelfAssetsDto.FineCostGoldGrams"/>). Both
/// sides answer "what would this count for on a fiş", which is what makes the addition legitimate — and it
/// replaces a headline that counted the shelves in physical metal and the drawers at the catalog's own
/// figures, disagreeing with every other screen of the tenant in two different directions.</para>
///
/// <para><b><c>null</c> means withheld.</b> Half of this total is a cost, so the whole of it leaves with
/// that half for a caller without <c>CanSeeProductCost</c>: printed beside a visible
/// <see cref="VaultAssetsDto.FineGoldGrams"/> it would hand the hidden half back by subtraction.</para>
/// </param>
/// <param name="FineSilverGrams"><inheritdoc cref="FineGoldGrams"/></param>
/// <remarks>
/// <para><b>The shelf half is what the tenant paid; the drawer half is not.</b> A piece's has carries its
/// işçilik and the metal inside it does not — the ring in the fixture counts 5,131 has and holds 4,626 —
/// so this is the figure that must never sit beside a bare metal weight for the same pieces and invite
/// the subtraction, which reads as a permanent loss equal to the tenant's own labour. A drawer row carries no
/// labour at all: the spread between its has milyemi and the metal is the tenant's margin, not a cost, and
/// the Kasa screen has always shown it to every role.</para>
///
/// <para><b>What must never be summed</b>, in the order somebody will be tempted to:</para>
/// <list type="bullet">
/// <item>A has total that values <i>cash</i> at today's gold rate — the Kasa screen's, or this
/// screen's own <see cref="MoneyInGoldDto"/> — and the metal figures. The sum would be part gold and
/// part money-dressed-as-gold under a heading reading "elimdeki altın" — grams a jeweler would go
/// looking for and find as banknotes. The drawer half here comes from a metal-only fold where cash
/// contributes zero by construction; the money's has is printed on the money card instead.</item>
/// <item>Gold grams and silver grams. Lira and grams. Lira and dollars.</item>
/// <item>Any total and <see cref="ShelfAssetsDto.IncompleteProductCount"/>. Those pieces hold real
/// metal and contribute none of it; the count is the honest remainder, not an addend.</item>
/// <item><see cref="FixedCostStockDto.Cost"/> and anything at all. It is money the tenant spent, beside
/// metal it holds and cash it has — three substances, and the only sum they permit is the wrong one.
/// Its currencies do not sum with each other either.</item>
/// <item>A withheld <c>null</c> and anything. It is not nought grams; it is a figure this reader does
/// not get, and the drawer half beside it is the whole of what they may add up.</item>
/// </list>
/// </remarks>
/// <param name="Bank">
/// Money at the tenant's bank accounts, one line per account and kept apart from the drawers' cash.
/// </param>
/// <param name="MoneyInGold">The drawers' cash and the bank's money together, in has at today's rate.</param>
/// <remarks>
/// <para><b>Apart on the screen.</b> Money is the tenant's wherever it is kept, which is the whole reason
/// an account is a vault — but this screen answers what is where. One of these you can open and count;
/// the other you read off a statement, and folding them would print a "kasadaki para" a morning count
/// can never agree with.</para>
///
/// <para>Empty for anyone with a store: an account stands in no branch, so the narrowing that gives a
/// seller their own drawers drops accounts entirely — which is the visibility the tenant asked for.</para>
/// </remarks>
public sealed record AssetsDto(
    int? StoreId,
    decimal? FineGoldGrams,
    decimal? FineSilverGrams,
    VaultAssetsDto Vault,
    IReadOnlyList<BankBalanceDto> Bank,
    MoneyInGoldDto MoneyInGold,
    ShelfAssetsDto Shelf
);
