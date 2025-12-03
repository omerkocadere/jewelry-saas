namespace KuyumSmart.Application.Common.Interfaces;

/// <summary>
/// Service for retrieving current exchange rates with validation.
/// Implements the business logic previously in V_Rates SQL view.
/// </summary>
public interface IExchangeRateService
{
    /// <summary>
    /// Gets the current validated gold (XAU) buying rate in TRY.
    /// Validates:
    /// - Price difference between Harem and AltinKaynak sources (max 20 units)
    /// - Data freshness (max 15 minutes old)
    /// </summary>
    /// <param name="cancellationToken">Cancellation token</param>
    /// <returns>
    /// Success with the gold rate, or failure with:
    /// - ExchangeRateErrors.PriceDifferenceTooHigh if sources differ by more than 20
    /// - ExchangeRateErrors.RatesStale if data is older than 15 minutes
    /// - ExchangeRateErrors.RatesUnavailable if no rate data found
    /// </returns>
    Task<Result<decimal>> GetCurrentGoldRateAsync(CancellationToken cancellationToken = default);
}
