using KuyumSmart.Application.Common.Interfaces.Services;
using KuyumSmart.Application.Common.Models;
using KuyumSmart.Domain.ExchangeRates;

namespace KuyumSmart.Application.Products.Common;

/// <summary>
/// Immutable snapshot of exchange rates needed to calculate a product's display price.
/// Build once per query (before any per-item loop) and reuse across all items to avoid
/// redundant allocations.
/// </summary>
/// <param name="Metals">Gold and silver gram rates in <paramref name="DisplayCurrency"/>. Either may be null when unavailable or anomalous.</param>
/// <param name="DisplayCurrency">The currency the tenant wants prices shown in.</param>
/// <param name="ConversionRates">
/// Multipliers from each source <see cref="Domain.Products.DisplayCurrency"/> to <paramref name="DisplayCurrency"/>.
/// <c>sourcePrice × factor = displayPrice</c>. Self-conversion = <c>1.0m</c>.
/// Used for <c>FixedCost</c> products whose cost may be denominated in any supported currency.
/// Always contains TRY, USD, and EUR entries.
/// </param>
public sealed record PriceCalculationContext(
    MetalRatesResult Metals,
    DisplayCurrency DisplayCurrency,
    IReadOnlyDictionary<DisplayCurrency, decimal?> ConversionRates
)
{
    public MetalRate? Gold => Metals.Gold;
    public MetalRate? Silver => Metals.Silver;
}
