using KuyumSmart.Domain.ExchangeRates;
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

/// <summary>One valuable a drawer holds, and what it counts for in has.</summary>
/// <param name="Quantity">In the valuable's own unit: pieces for a coin, grams for metal, money for cash.</param>
/// <param name="FineValue">
/// Grams of <paramref name="FineMetal"/>, rounded to three decimals — or <c>null</c> when nothing can
/// say: sterling, cash in a currency the feed is silent on, a coin the catalog no longer carries. Null
/// rather than zero, because zero would report the row as worthless and the total as whole.
/// </param>
/// <param name="FineMetal">
/// The register this row is counted in. Coins, hurda, gold bars and cash are has altın; a silver bar
/// is has gümüş and is never converted into gold.
/// </param>
/// <param name="FloatsWithRate">
/// True for cash: its has value is the amount divided by today's has altın rate, so it moves between
/// two refreshes while every metal row stays put.
/// </param>
public sealed record VaultHoldingDto(
    ValuableRefDto Asset,
    decimal Quantity,
    decimal? FineValue,
    FineMetal FineMetal,
    bool FloatsWithRate
);

/// <summary>A has altın gram rate a drawer's cash was valued at.</summary>
/// <param name="AsOf">
/// When the quote was read, or when the tenant set its own figure — so the card can say how old the
/// number its cash is measured by is. <c>null</c> only for a figure somebody typed on a fiş, which
/// this read never uses.
/// </param>
/// <param name="Source">
/// Which board answered: the market, or the tenant's own has fiyatı.
/// </param>
/// <remarks>
/// <b>The source is on the card because one of the two can go stale.</b> A feed quote is as old as its
/// <see cref="AsOf"/> and no older; a tenant figure outranks the feed and stays in force until its owner
/// changes it, so a drawer measured by one is measured by a decision rather than by a reading. Printed
/// without saying which, the two look identical and only one of them is a number somebody has to
/// revisit.
/// </remarks>
public sealed record PureGoldRateQuoteDto(
    DisplayCurrency Currency,
    decimal Price,
    DateTimeOffset? AsOf,
    PureGoldRateSource Source
)
{
    /// <summary>The board's has altın rates for <paramref name="valued"/>, in currency order.</summary>
    /// <param name="valued">
    /// The currencies whose money was actually valued. A rate beside a card that holds none of that money
    /// explains no figure on it.
    /// </param>
    public static IReadOnlyList<PureGoldRateQuoteDto> ListOf(ValuationBoard board, IEnumerable<DisplayCurrency> valued)
    {
        var wanted = valued.ToHashSet();

        return
        [
            .. board
                .GoldRates.Where(rate => wanted.Contains(rate.Key))
                .OrderBy(rate => rate.Key)
                .Select(rate => new PureGoldRateQuoteDto(
                    rate.Key,
                    rate.Value.Price,
                    rate.Value.AsOf,
                    rate.Value.Source
                )),
        ];
    }
}

/// <summary>Every valuable this drawer has ever held, with what is in it now.</summary>
/// <remarks>
/// <para><b>Not <see cref="VaultSummaryDto.Holdings"/>, and the difference is the whole point.</b>
/// That list drops anything that reached zero, because a phone card has no room for "0 çeyrek". This
/// one keeps it: the question it answers is "which valuables can I look through the history of", and
/// an emptied row is usually the one somebody is hunting.</para>
///
/// <para>Read straight off <c>VaultBalance</c> rather than scanned out of the movements.
/// <c>VaultPosting</c> is the drawer's single writer and opens a balance row for any valuable it has
/// never seen, and a row that reaches zero is kept — so these rows <i>are</i> the complete set, at one
/// index seek instead of a DISTINCT over a drawer's whole history.</para>
/// </remarks>
public sealed record VaultAssetOptionDto(ValuableRefDto Asset, decimal Quantity);

/// <summary>One person who recorded a movement on a drawer — an option of the history's person filter.</summary>
/// <param name="Id">The user's id: what the history filters by.</param>
/// <param name="FullName">
/// The name on the person's latest movement here — a snapshot, so it still reads after they leave.
/// </param>
public sealed record VaultActorOptionDto(int Id, string FullName);

/// <summary>A vault as the admin list and the picker show it.</summary>
/// <param name="StoreId">Null for a bank account, which stands in no branch.</param>
/// <param name="Currency">The money a bank account is held in. Null for a drawer.</param>
/// <param name="IsStoreDefault">
/// Its store's own kasa — worked by everyone in the store, so the admin list reads it as staffed with
/// nobody assigned, and the edit form keeps it in its store.
/// </param>
/// <param name="CanDelete">
/// Nothing refers to it and it is not a store's own kasa — so the edit form offers "Sil". A drawer with
/// a history can only be closed.
/// </param>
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
    bool IsStoreDefault,
    int AssignedUserCount,
    bool CanDelete
);

/// <summary>A drawer, as a picker lists it. Names only — never balances.</summary>
/// <param name="CanWork">
/// Whether the caller may work this drawer — assigned to it, their own store's kasa, or an admin.
/// Sent rather than filtered out, because the two ends of a transfer ask opposite questions of the
/// same list: the source must be one of theirs, the target must not have to be.
/// </param>
/// <param name="Kind">
/// Which sort of place this is. Both are listed and the caller narrows: a count and a transfer reach a
/// bank account, a fiş never does. Sent rather than split into two endpoints, so a screen that wants
/// both does not have to merge two lists and re-sort them.
/// </param>
/// <param name="IsStoreDefault">Its store's own kasa: the one a picker starts on.</param>
public sealed record VaultOptionDto(
    int Id,
    string Name,
    string? Code,
    VaultKind Kind,
    int? StoreId,
    bool CanWork,
    bool IsStoreDefault
);

/// <summary>A drawer with what is in it, measured in has — the Kasa screen's card.</summary>
/// <param name="Holdings">
/// Every valuable the drawer holds, cash first, with nothing at zero. Visible to every role: a drawer
/// holds no shelf stock, so nothing here can be subtracted from anything to reach a workmanship.
/// </param>
/// <param name="TotalPureGold">
/// The has altın of every valued gold row, cash included at today's rate. Only ever a sum of the rows
/// above it — see <paramref name="IsTotalPureGoldComplete"/> for when that is not every gold row.
/// </param>
/// <param name="IsTotalPureGoldComplete">
/// False when a gold row has no <see cref="VaultHoldingDto.FineValue"/> — sterling the feed quotes no
/// pair for, a coin the catalog no longer carries. The total then leaves that row out, and the screen
/// must say so rather than present a short figure as the drawer's gold.
/// </param>
/// <param name="TotalPureSilver">
/// The has gümüş of the silver rows, kept apart: silver is never converted into gold.
/// </param>
/// <param name="IsTotalPureSilverComplete">
/// The same question for silver, answered on its own rows.
/// <para><b>Per register, because one flag for both was a lie about one of them.</b> A drawer holding
/// an unvalued sterling note and a 999 bar has a gold total that is short and a silver total that is
/// exactly right; a single flag marked both, and a warning printed over a figure that is whole teaches
/// the jeweler to disbelieve the one that is not.</para>
/// </param>
/// <param name="Rates">
/// The has altın rates the drawer's cash was divided by, one per currency it holds and has a rate
/// for. Empty for a drawer with no valued cash — nothing on its card moves with the rate.
/// </param>
/// <param name="IsStoreDefault">Its store's own kasa: the drawer the counter starts on.</param>
/// <param name="Currency">
/// The money a bank account holds, and the only thing it may hold (<c>Vault.Holds</c>) — so a screen
/// recording into one asks for an amount rather than offering valuables the server would refuse.
/// <c>null</c> for a drawer.
/// </param>
public sealed record VaultSummaryDto(
    int Id,
    string Name,
    string? Code,
    VaultKind Kind,
    SettlementUnit? Currency,
    int? StoreId,
    string? StoreName,
    bool IsActive,
    bool IsStoreDefault,
    IReadOnlyList<VaultHoldingDto> Holdings,
    decimal TotalPureGold,
    bool IsTotalPureGoldComplete,
    decimal TotalPureSilver,
    bool IsTotalPureSilverComplete,
    IReadOnlyList<PureGoldRateQuoteDto> Rates
);

/// <summary>A user assigned to a drawer.</summary>
/// <param name="IsDeleted">
/// The account has since been closed. Reported rather than dropped — a drawer that quietly forgets
/// it was assigned to someone reads as unstaffed, and the admin never learns there is a row to clear.
/// </param>
public sealed record VaultUserDto(int UserId, string FullName, bool IsDeleted, DateTimeOffset AssignedAt);
