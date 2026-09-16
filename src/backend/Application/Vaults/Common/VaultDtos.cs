using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Valuables;
using KuyumSmart.Domain.Vaults;

namespace KuyumSmart.Application.Vaults.Common;

/// <summary>
/// A valuable, as it travels over the wire.
/// </summary>
/// <remarks>
/// The four discriminator columns plus the key computed from them. The key is sent rather than
/// recomputed on the client so the drawer and the screen group rows by the same string — a second
/// implementation of <see cref="ValuableRef.AssetKey"/> in TypeScript is a second thing to get wrong.
/// </remarks>
public sealed record ValuableRefDto(
    ValuableKind Kind,
    SettlementUnit? Currency,
    Karat? Purity,
    int? GoldCoinId,
    string AssetKey
)
{
    public static ValuableRefDto From(ValuableRef asset) =>
        new(asset.Kind, asset.Currency, asset.Purity, asset.GoldCoinId, asset.AssetKey);
}

/// <summary>How much of one valuable a drawer holds.</summary>
/// <param name="PureGoldGrams">
/// The fine gold in this row. Zero for cash and for silver — recomputed on every read from the coin
/// catalog and the karat table rather than stored, so a corrected coin weight fixes every drawer at
/// once instead of only the rows written after it.
/// </param>
public sealed record VaultBalanceDto(
    ValuableRefDto Asset,
    decimal Quantity,
    decimal PureGoldGrams,
    decimal PureSilverGrams
);

/// <summary>Where a movement's row leads, when it leads anywhere.</summary>
/// <remarks>
/// <b>Not <see cref="VaultSourceKind"/>, and confusing the two is the bug this exists to prevent.</b>
/// The source kind says what <i>wrote</i> the movement; this says what a reader can <i>open</i>. They
/// part company on a collection: the source is a <c>CurrentAccountEntry</c> and the thing worth
/// opening is the customer's statement — a different id entirely. One enum for both is how a row ends
/// up pointing at <c>/customers/418/statement</c> with a ledger-entry id in it.
/// </remarks>
public enum VaultMovementLinkTarget
{
    SaleDocument = 1,
    VaultTransfer = 2,
    CustomerStatement = 3,
}

/// <summary>The one place a movement row can send its reader.</summary>
/// <param name="Id">
/// The id to open — <b>never</b> the movement's <c>SourceId</c>. See <see cref="VaultMovementLinkTarget"/>.
/// </param>
/// <param name="Label">
/// What the reader sees: a fiş number, the drawer at the other end of a transfer, a customer's name.
/// The label rather than the id, because "Transfer Çıkışı · #418" answers nothing anybody asked and
/// "Transfer Çıkışı · Depo" answers where it went.
/// </param>
public sealed record VaultMovementLinkDto(VaultMovementLinkTarget Target, int Id, string Label);

/// <summary>Every valuable this drawer has ever held, with what is in it now.</summary>
/// <remarks>
/// <para><b>Not <see cref="VaultSummaryDto.Balances"/>, and the difference is the whole point.</b>
/// That list drops cash and drops anything that reached zero, because a phone card has no room for
/// "0 çeyrek". This one keeps both: the question it answers is "which valuables can I look through
/// the history of", and an emptied row is usually the one somebody is hunting.</para>
///
/// <para>Read straight off <c>VaultBalance</c> rather than scanned out of the movements.
/// <c>VaultPosting</c> is the drawer's single writer and opens a balance row for any valuable it has
/// never seen, and a row that reaches zero is kept — so these rows <i>are</i> the complete set, at one
/// index seek instead of a DISTINCT over a drawer's whole history.</para>
/// </remarks>
public sealed record VaultAssetOptionDto(
    ValuableRefDto Asset,
    decimal Quantity,
    decimal PureGoldGrams,
    decimal PureSilverGrams
);

/// <summary>One movement, as a drawer's history lists it.</summary>
/// <param name="Quantity">
/// Signed as stored — positive means the drawer holds more afterwards. A running list reads better
/// with one column and a sign than with separate in and out columns.
/// </param>
/// <param name="BalanceAfter">
/// What the drawer held of <paramref name="Asset"/> immediately after this movement — the column that
/// answers "neden 32.000 var".
///
/// <para><b>Null unless the query names exactly one valuable, and that is a decision rather than a
/// limit.</b> A drawer's history is a stream of unlike things, so a running column down a mixed list
/// prints ₺32.000, then 5 adet, then 9,99 gr: three numbers in three units that look like a series and
/// are not. The same rule that keeps lira out of the has totals keeps this column out of the
/// unfiltered list. <b>The server decides it, not the client</b> — a screen cannot ask for a figure
/// that would be meaningless.</para>
///
/// <para><b>Also null while a movement-type filter is on.</b> A type filter punches holes in the
/// order, and the movements it hides moved the drawer all the same; walking down past them would print
/// a plausible wrong number. A date range does not do this — it is contiguous in the sort order.</para>
///
/// <para><b>Counted back from the drawer, never replayed forward.</b> <c>VaultPosting</c> is the only
/// writer that moves a balance, so for one drawer and one valuable the <c>VaultBalance</c> row <i>is</i>
/// the sum of every movement. See <c>RunningBalance</c>.</para>
///
/// <para>Null too when the drawer has no balance row for the named valuable: there is nothing to count
/// back from, and zero would be an assertion.</para>
/// </param>
/// <param name="CostBasisPureGold">
/// What the drawer gave up, in grams of fine gold: what the valuable cost coming in, what was
/// relieved from the average going out. <c>null</c> on a movement nothing could value.
/// </param>
/// <param name="PureGoldValue">
/// What the movement was worth in metal at the rate it moved: what was paid coming in, what it
/// fetched going out.
/// </param>
/// <param name="RealizedProfitPureGold">
/// What the movement earned — the gap between the two above, read in the direction of travel.
/// <b>Withheld, with the cost basis, from a reader who may not see earnings</b> — see
/// <c>EarningsConfidentiality</c>.
/// </param>
/// <param name="Link">
/// Where this row's reader can go, or <c>null</c> when there is nowhere. A count adjustment and a
/// hand-typed deposit have no document to open — and their own type label already says where they came
/// from, so a chip beside it would be a stutter.
/// </param>
public sealed record VaultMovementDto(
    int Id,
    DateTimeOffset OccurredAt,
    ValuableRefDto Asset,
    decimal Quantity,
    VaultMovementType MovementType,
    VaultSourceKind SourceKind,
    int? SourceId,
    decimal? UnitPrice,
    decimal? Amount,
    SettlementUnit? ValuationCurrency,
    string? Description,
    string ActorFullName,
    decimal? BalanceAfter,
    decimal? CostBasisPureGold,
    decimal? PureGoldValue,
    decimal? RealizedProfitPureGold,
    VaultMovementLinkDto? Link
);

/// <summary>A vault as the admin list and the picker show it.</summary>
/// <param name="StoreId">Null for a bank account, which stands in no branch.</param>
/// <param name="Currency">The money a bank account is held in. Null for a drawer.</param>
public sealed record VaultDto(
    int Id,
    string Name,
    string? Code,
    string? Description,
    VaultKind Kind,
    int? StoreId,
    string? StoreName,
    SettlementUnit? Currency,
    string? Iban,
    bool IsActive,
    int AssignedUserCount
);

/// <summary>A drawer, as a picker lists it. Names only — never balances.</summary>
/// <param name="IsAssigned">
/// Whether the caller may work this drawer. Sent rather than filtered out, because the two ends of a
/// transfer ask opposite questions of the same list: the source must be one of theirs, the target must
/// not have to be.
/// </param>
/// <param name="Kind">
/// Which sort of place this is. Both are listed and the caller narrows: a count and a transfer reach a
/// bank account, a fiş never does. Sent rather than split into two endpoints, so a screen that wants
/// both does not have to merge two lists and re-sort them.
/// </param>
public sealed record VaultOptionDto(int Id, string Name, string? Code, VaultKind Kind, int? StoreId, bool IsAssigned);

/// <summary>A drawer with what is in it — the ⭐ "kasamda ne var" answer.</summary>
/// <param name="TotalPureGoldGrams">
/// Every gold row in the drawer reduced to fine grams and summed. The one figure that <i>can</i> be
/// totalled across rows: çeyrek, hurda and külçe are only comparable once each is has.
/// </param>
/// <param name="CashByCurrency">
/// Cash kept apart by currency and never summed with the rest. Lira and dollars share no scale, and a
/// total over both is a number in no unit at all.
/// </param>
public sealed record VaultSummaryDto(
    int Id,
    string Name,
    string? Code,
    VaultKind Kind,
    int? StoreId,
    string? StoreName,
    bool IsActive,
    IReadOnlyList<VaultBalanceDto> Balances,
    IReadOnlyList<CashBalanceDto> CashByCurrency,
    decimal TotalPureGoldGrams,
    decimal TotalPureSilverGrams,
    DateTimeOffset? LastMovementAt
);

/// <summary>Cash of one currency in a drawer.</summary>
public sealed record CashBalanceDto(SettlementUnit Currency, decimal Amount);

/// <summary>A user assigned to a drawer.</summary>
/// <param name="IsDeleted">
/// The account has since been closed. Reported rather than dropped — a drawer that quietly forgets
/// it was assigned to someone reads as unstaffed, and the admin never learns there is a row to clear.
/// </param>
public sealed record VaultUserDto(int UserId, string FullName, bool IsDeleted, DateTimeOffset AssignedAt);
