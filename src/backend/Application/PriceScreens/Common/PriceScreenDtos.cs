using KuyumSmart.Domain.PriceScreens;
using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Application.PriceScreens.Common;

/// <summary>One line on a price screen: what it is, and the shop's buy and sell price for one unit.</summary>
/// <remarks>
/// Final prices only. How a price was made — milyem, spread, has content — never leaves the server:
/// whatever reaches a TV's browser is public, and a margin plus a purity is the shop's cost.
/// </remarks>
/// <param name="AssetKey">The valuable's key (<c>BAR:24</c>, <c>COIN:3</c>, <c>CASH:USD</c>).</param>
/// <param name="CoinCode">The coin's catalog code (<c>CEYREK_YENI</c>) — the screen has no session to look it up with.</param>
/// <param name="Buy">What the shop pays for one unit, or <c>null</c> when nothing quotes it right now.</param>
/// <param name="Sell">What the shop charges for one unit, or <c>null</c> when nothing quotes it right now.</param>
public sealed record PriceScreenRowDto(
    string AssetKey,
    ValuableKind Kind,
    Karat? Purity,
    SettlementUnit? Currency,
    string? CoinCode,
    decimal? Buy,
    decimal? Sell
);

/// <summary>Everything a TV draws: who the shop is, how it looks, and its prices.</summary>
/// <param name="QuoteCurrency">The currency every price on the screen is in — the shop's own.</param>
/// <param name="PricesAsOf">When the feed behind the prices last read, or <c>null</c> when it is silent.</param>
/// <param name="ServerTime">The server's clock when this was drawn. A TV's own clock is often wrong; its display clock runs off this.</param>
public sealed record PriceScreenDto(
    string TenantName,
    string StoreName,
    string? LogoUrl,
    PriceScreenTheme Theme,
    string? Announcement,
    DisplayCurrency QuoteCurrency,
    IReadOnlyList<PriceScreenRowDto> Rows,
    DateTimeOffset? PricesAsOf,
    DateTimeOffset ServerTime
);

/// <summary>A screen's own settings and the shop around it — read once, cached until one of them changes.</summary>
internal sealed record PriceScreenConfig(
    int ScreenId,
    string TenantName,
    string StoreName,
    string? LogoKey,
    PriceScreenTheme Theme,
    string? Announcement,
    IReadOnlyList<string> VisibleAssets,
    bool ShowCurrencies,
    DisplayCurrency QuoteCurrency
);

/// <summary>One catalog valuable priced on both sides, flattened so it caches as plain data.</summary>
internal sealed record QuotedValuable(
    string AssetKey,
    ValuableKind Kind,
    Karat? Purity,
    SettlementUnit? Currency,
    int? GoldCoinId,
    string? CoinCode,
    decimal? Buy,
    decimal? Sell
);

/// <summary>Every catalog valuable priced for one shop, and when the feed behind them last read.</summary>
internal sealed record ScreenQuotes(IReadOnlyList<QuotedValuable> Rows, DateTimeOffset? AsOf);
