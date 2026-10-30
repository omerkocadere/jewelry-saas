using System.ComponentModel;
using KuyumSmart.Domain.PriceScreens;
using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Application.PriceScreens.Common;

/// <summary>One line on a price screen: what it is, and the tenant's buy and sell price for one unit — a gram, a piece, a note.</summary>
/// <remarks>
/// Final prices only. How a price was made — milyem, spread, has content — never leaves the server:
/// whatever reaches a TV's browser is public, and a margin plus a purity is the tenant's cost.
/// </remarks>
/// <param name="AssetKey">The line's key (<c>PURE:GOLD</c>, <c>BAR:24</c>, <c>COIN:3</c>, <c>CASH:USD</c>).</param>
/// <param name="CoinCode">The coin's catalog code (<c>CEYREK_YENI</c>) — the screen has no session to look it up with.</param>
/// <param name="Buy">What the tenant pays for one unit, or <c>null</c> when nothing quotes it right now.</param>
/// <param name="Sell">What the tenant charges for one unit, or <c>null</c> when nothing quotes it right now.</param>
public sealed record PriceScreenRowDto(
    string AssetKey,
    PriceScreenLineKind Kind,
    Karat? Purity,
    SettlementUnit? Currency,
    string? CoinCode,
    decimal? Buy,
    decimal? Sell
);

/// <summary>Everything a price board draws — a TV's, or the app's own: who the tenant is, how it looks, and its prices.</summary>
/// <param name="StoreName">The branch a TV stands in, or <c>null</c> on the app's board, which is the whole tenant's.</param>
/// <param name="Theme">A TV's light or dark. The app's board draws in the app's own theme and carries the TV default.</param>
/// <param name="Announcement">A TV's running line, or <c>null</c> when it has none — the app's board never does.</param>
/// <param name="QuoteCurrency">The currency every price on the board is in — the tenant's own.</param>
/// <param name="PricesAsOf">When the feed behind the prices last read, or <c>null</c> when it is silent.</param>
/// <param name="ServerTime">The server's clock when this was drawn. A TV's own clock is often wrong; its display clock runs off this.</param>
public sealed record PriceScreenDto(
    string TenantName,
    string? StoreName,
    string? LogoUrl,
    PriceScreenTheme Theme,
    string? Announcement,
    DisplayCurrency QuoteCurrency,
    IReadOnlyList<PriceScreenRowDto> Rows,
    DateTimeOffset? PricesAsOf,
    DateTimeOffset ServerTime
);

/// <summary>What every board of a tenant shares — its name, its logo, its currency and its currency notice.</summary>
/// <param name="ShowCurrencies">Whether the owner has accepted the notice that lets notes on a board at all.</param>
/// <remarks>Immutable, so the cache hands every board the one copy instead of deserializing one per tick.</remarks>
[ImmutableObject(true)]
internal sealed record TenantBoardSettings(
    string TenantName,
    string? LogoKey,
    bool ShowCurrencies,
    DisplayCurrency QuoteCurrency
)
{
    /// <summary>
    /// Whether a board of this tenant can ever draw a line — and so whether a screen is offered it at all.
    /// Notes only on a lira board: the tenant's spread on a note is against lira, and a dollar board's euro
    /// row would be one conversion rate on both sides. Never the tenant's own currency against itself.
    /// </summary>
    public bool CanDraw(PriceScreenLineKind kind, SettlementUnit? currency) =>
        kind != PriceScreenLineKind.Cash
        || (QuoteCurrency == ValuationRates.SpreadQuoteCurrency && currency?.ToDisplayCurrency() != QuoteCurrency);

    /// <summary>
    /// Whether its boards draw a line now: what they can, with notes only once the tenant has accepted the
    /// currency notice — on a TV and on the app's board alike, since a tenant's own computer can face its
    /// window as well as any TV.
    /// </summary>
    public bool Draws(PriceScreenRowDto row) =>
        CanDraw(row.Kind, row.Currency) && (row.Kind != PriceScreenLineKind.Cash || ShowCurrencies);
}

/// <summary>A screen's own settings, and the tenant around it.</summary>
internal sealed record PriceScreenConfig(
    string StoreName,
    PriceScreenTheme Theme,
    string? Announcement,
    IReadOnlyList<string> VisibleAssets,
    TenantBoardSettings Tenant
);

/// <summary>Every board line priced for one tenant, and when the feed behind them last read.</summary>
/// <remarks>Immutable, so the cache hands every board of the tenant the one copy instead of deserializing one per tick.</remarks>
[ImmutableObject(true)]
internal sealed record ScreenQuotes(IReadOnlyList<PriceScreenRowDto> Rows, DateTimeOffset? AsOf);
