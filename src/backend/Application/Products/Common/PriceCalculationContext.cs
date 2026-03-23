using KuyumSmart.Application.Common.Interfaces.Services;
using KuyumSmart.Domain.ExchangeRates;

namespace KuyumSmart.Application.Products.Common;

/// <summary>
/// Immutable snapshot of exchange rates needed to calculate a product's display price.
/// Build once per query (before any per-item loop) and reuse across all items to avoid
/// redundant allocations.
/// </summary>
/// <param name="Gold">Gold gram rate (price + provider). Null when unavailable or anomalous.</param>
/// <param name="Silver">Silver gram rate (price + provider). Null when unavailable or anomalous.</param>
/// <param name="DisplayCurrency">The currency the tenant wants prices shown in.</param>
/// <param name="FiatTryRates">
/// Fiat cross rates keyed by <see cref="Domain.Products.DisplayCurrency"/>.
/// Used to convert <c>FixedCost</c> (which is denominated in an arbitrary currency)
/// back to TRY before applying the display-currency conversion.
/// Always contains TRY (1.0m), USD, and EUR — all supported <see cref="DisplayCurrency"/> values.
/// </param>
public sealed record PriceCalculationContext(
    RateInfo? Gold,
    RateInfo? Silver,
    DisplayCurrency DisplayCurrency,
    IReadOnlyDictionary<DisplayCurrency, decimal?> FiatTryRates
);
