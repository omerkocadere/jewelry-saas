using KuyumSmart.Application.Admin.Health;
using KuyumSmart.Domain.ExchangeRates;

namespace KuyumSmart.Application.Common.Interfaces.Services;

/// <summary>
/// Service for retrieving current exchange rates with validation.
/// Implements the business logic previously in V_Rates SQL view.
/// </summary>
public interface IExchangeRateService
{
    /// <summary>
    /// Gets the current validated exchange rate for the specified currency with full cross-provider validation.
    /// Returns detailed validation result including rates from both providers, preferred source, and agreement status.
    ///
    /// Validation Strategy:
    /// 1. Fetches latest rates from both Harem and Altinkaynak
    /// 2. Cross-validates price difference (must be ≤ 20 TL)
    /// 3. Performs anomaly detection against historical average
    /// 4. Selects best source based on validation results
    ///
    /// Use this for health monitoring and detailed diagnostics.
    /// </summary>
    /// <param name="currencyCode">Currency to retrieve (XAU_TRY or USD_TRY)</param>
    /// <param name="cancellationToken">Cancellation token</param>
    /// <returns>
    /// Success with CurrencyValidationResult containing both provider rates and validation details, or failure with:
    /// - ExchangeRateErrors.PriceDifferenceTooHigh if sources differ significantly and both fail historical validation
    /// - ExchangeRateErrors.RatesStale if no fresh data from any provider
    /// - ExchangeRateErrors.AnomalousPriceDetected if both sources deviate from historical average
    /// </returns>
    Task<Result<CurrencyValidationResult>> GetValidatedCurrencyRateAsync(
        CurrencyCode currencyCode,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// Convenience method for getting the current validated gold (XAU) buying rate in TRY.
    /// Returns only the best price as decimal (simplified for business logic usage).
    /// </summary>
    Task<Result<decimal>> GetCurrentGoldRateAsync();
}
