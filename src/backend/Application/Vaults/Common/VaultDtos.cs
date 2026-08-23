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

/// <summary>One movement, as a drawer's history lists it.</summary>
/// <param name="Quantity">
/// Signed as stored — positive means the drawer holds more afterwards. A running list reads better
/// with one column and a sign than with separate in and out columns.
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
    string ActorFullName
);

/// <summary>A drawer as the admin list and the picker show it.</summary>
public sealed record VaultDto(
    int Id,
    string Name,
    string? Code,
    string? Description,
    int StoreId,
    string StoreName,
    bool IsActive,
    int AssignedUserCount
);

/// <summary>A drawer, as a picker lists it. Names only — never balances.</summary>
/// <param name="IsAssigned">
/// Whether the caller may work this drawer. Sent rather than filtered out, because the two ends of a
/// transfer ask opposite questions of the same list: the source must be one of theirs, the target must
/// not have to be.
/// </param>
public sealed record VaultOptionDto(int Id, string Name, string? Code, int StoreId, bool IsAssigned);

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
    int StoreId,
    string StoreName,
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
