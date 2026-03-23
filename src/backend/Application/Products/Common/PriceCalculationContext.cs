namespace KuyumSmart.Application.Products.Common;

/// <summary>
/// Immutable snapshot of exchange rates needed to calculate a product's display price.
/// Build once per query (before any per-item loop) and reuse across all items to avoid
/// redundant allocations.
/// </summary>
/// <param name="GoldRate">Gold gram rate in TRY. Null when the rate is stale or unavailable.</param>
/// <param name="SilverRate">Silver gram rate in TRY. Null when stale/unavailable.</param>
/// <param name="DisplayCurrencyRate">
/// TRY → <paramref name="DisplayCurrency"/> conversion rate (e.g. 1 TRY = 1/rate units).
/// Null for TRY display currency (no conversion needed).
/// </param>
/// <param name="DisplayCurrency">The currency the tenant wants prices shown in.</param>
/// <param name="FiatTryRates">
/// Fiat cross rates keyed by <see cref="Domain.Products.DisplayCurrency"/>.
/// Used to convert <c>FixedCost</c> (which is denominated in an arbitrary currency)
/// back to TRY before applying the display-currency conversion.
/// TRY is always 1.0m when present. May be empty for MetalRate-only queries.
/// </param>
public sealed record PriceCalculationContext(
    decimal? GoldRate,
    decimal? SilverRate,
    decimal? DisplayCurrencyRate,
    DisplayCurrency DisplayCurrency,
    IReadOnlyDictionary<DisplayCurrency, decimal?> FiatTryRates
);
