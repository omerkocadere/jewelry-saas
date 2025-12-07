using KuyumSmart.Application.Common.Interfaces;
using KuyumSmart.Domain.ExchangeRates;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace KuyumSmart.Infrastructure.Services;

/// <summary>
/// Service for retrieving current exchange rates with multi-source validation.
/// Implements the business logic previously in V_Rates SQL view.
///
/// Validation Strategy:
/// 1. If both sources available: Cross-validate (diff ≤ 20 TL)
/// 2. If only one source: Validate against recent historical average (anomaly detection)
/// 3. If both sources differ significantly: Use the one closer to historical average
/// 4. If no sources: Return error
///
/// Performance Notes:
/// - Data arrives every 3 seconds from 2 providers
/// - Queries optimized with composite index (Provider, CurrencyCode, QueryDate)
/// - Historical average uses (CurrencyCode, QueryDate) index
/// - 1 hour window = ~2400 rows for AVG calculation (acceptable)
/// </summary>
public class ExchangeRateService(
    IApplicationDbContext dbContext,
    TimeProvider timeProvider,
    ILogger<ExchangeRateService> logger,
    IHostEnvironment hostEnvironment
) : IExchangeRateService
{
    /// <summary>
    /// Maximum allowed price difference between Harem and AltinKaynak sources.
    /// </summary>
    private const decimal MaxPriceDifferenceThreshold = 20m;

    /// <summary>
    /// Maximum allowed deviation from historical average (percentage).
    /// If a single source deviates more than this from recent average, it's considered anomalous.
    /// </summary>
    private const decimal MaxDeviationPercentage = 5m;

    /// <summary>
    /// Maximum age of rate data in minutes before it's considered stale.
    /// </summary>
    private const int MaxStaleMinutes = 15;

    /// <summary>
    /// Time window for calculating historical average (in hours).
    /// </summary>
    private const int HistoricalAverageHours = 1;

    /// <inheritdoc />
    public async Task<Result<CurrencyValidationResult>> GetValidatedCurrencyRateAsync(
        CurrencyCode currencyCode,
        CancellationToken cancellationToken = default
    )
    {
        var now = timeProvider.GetUtcNow();

        // TODO: Remove this temporary override after exchange rate data is live in production
        // PRODUCTION FIX: Change freshnessThreshold to now.AddMinutes(-MaxStaleMinutes)
        // This currently allows 30-day-old data for testing. In production, data older than 15 minutes should be rejected.
        var freshnessThreshold = now.AddDays(-30);
        var historicalCutoff = now.AddHours(-HistoricalAverageHours);

        // Get latest rate per provider - separate queries for guaranteed index seek
        var haremRate = await dbContext
            .ExchangeRates.Where(r =>
                r.Provider == Provider.Harem && r.CurrencyCode == currencyCode && r.QueryDate >= freshnessThreshold
            )
            .OrderByDescending(r => r.QueryDate)
            .FirstOrDefaultAsync(cancellationToken);

        var altinkaynakRate = await dbContext
            .ExchangeRates.Where(r =>
                r.Provider == Provider.Altinkaynak
                && r.CurrencyCode == currencyCode
                && r.QueryDate >= freshnessThreshold
            )
            .OrderByDescending(r => r.QueryDate)
            .FirstOrDefaultAsync(cancellationToken);

        // No fresh data from any source
        if (haremRate is null && altinkaynakRate is null)
        {
            logger.LogError("No fresh exchange rate data available (threshold: {Threshold})", freshnessThreshold);
            return Result.Failure<CurrencyValidationResult>(ExchangeRateErrors.RatesStale);
        }

        // Get historical average for anomaly detection
        var historicalAverage = await GetHistoricalAverageAsync(currencyCode, historicalCutoff);

        // Case 1: Both sources available - cross-validate
        if (haremRate is not null && altinkaynakRate is not null)
        {
            return ValidateWithBothSources(haremRate, altinkaynakRate, historicalAverage);
        }

        // Case 2: Only Harem available
        if (haremRate is not null)
        {
            var validationResult = ValidateWithHistoricalAverage(
                haremRate.BuyingPrice,
                historicalAverage,
                nameof(Provider.Harem)
            );

            if (validationResult.IsFailure)
            {
                return Result.Failure<CurrencyValidationResult>(validationResult.Error);
            }

            return Result.Success(
                new CurrencyValidationResult
                {
                    HaremRate = haremRate,
                    AltinkaynakRate = null,
                    BestPrice = haremRate.BuyingPrice,
                    PreferredProvider = Provider.Harem,
                    ProvidersAgree = false, // Only one provider available
                    PriceDifference = null,
                }
            );
        }

        // Case 3: Only Altinkaynak available
        logger.LogWarning(
            "{Provider} unavailable, falling back to {Fallback}",
            nameof(Provider.Harem),
            nameof(Provider.Altinkaynak)
        );

        var altinkaynakValidation = ValidateWithHistoricalAverage(
            altinkaynakRate!.BuyingPrice,
            historicalAverage,
            nameof(Provider.Altinkaynak)
        );

        if (altinkaynakValidation.IsFailure)
        {
            return Result.Failure<CurrencyValidationResult>(altinkaynakValidation.Error);
        }

        return Result.Success(
            new CurrencyValidationResult
            {
                HaremRate = null,
                AltinkaynakRate = altinkaynakRate,
                BestPrice = altinkaynakRate.BuyingPrice,
                PreferredProvider = Provider.Altinkaynak,
                ProvidersAgree = false, // Only one provider available
                PriceDifference = null,
            }
        );
    }

    /// <summary>
    /// Validates when both sources are available.
    /// Returns detailed validation result with both provider rates and cross-validation status.
    /// </summary>
    private Result<CurrencyValidationResult> ValidateWithBothSources(
        ExchangeRate haremRate,
        ExchangeRate altinkaynakRate,
        decimal? historicalAverage
    )
    {
        var priceDifference = Math.Abs(haremRate.BuyingPrice - altinkaynakRate.BuyingPrice);

        // Sources agree - use Harem (primary)
        if (priceDifference <= MaxPriceDifferenceThreshold)
        {
            logger.LogDebug(
                "Both sources agree. Harem: {Harem}, AltinKaynak: {AltinKaynak}, Diff: {Diff}",
                haremRate.BuyingPrice,
                altinkaynakRate.BuyingPrice,
                priceDifference
            );

            return Result.Success(
                new CurrencyValidationResult
                {
                    HaremRate = haremRate,
                    AltinkaynakRate = altinkaynakRate,
                    BestPrice = haremRate.BuyingPrice,
                    PreferredProvider = Provider.Harem,
                    ProvidersAgree = true,
                    PriceDifference = priceDifference,
                }
            );
        }

        // Sources disagree significantly
        logger.LogWarning(
            "Price difference too high! Harem: {Harem}, AltinKaynak: {AltinKaynak}, Diff: {Diff}",
            haremRate.BuyingPrice,
            altinkaynakRate.BuyingPrice,
            priceDifference
        );

        // If no historical data, we can't validate - reject
        if (historicalAverage is null || historicalAverage.Value == 0)
        {
            logger.LogError("Cannot validate rates - no historical data for comparison");
            return Result.Failure<CurrencyValidationResult>(ExchangeRateErrors.PriceDifferenceTooHigh);
        }

        // Try Harem first (primary source)
        var haremDeviation = Math.Abs(haremRate.BuyingPrice - historicalAverage.Value) / historicalAverage.Value * 100;
        if (haremDeviation <= MaxDeviationPercentage)
        {
            logger.LogWarning(
                "{Provider} validated against historical avg (deviation: {Dev}%).",
                nameof(Provider.Harem),
                haremDeviation
            );
            return Result.Success(
                new CurrencyValidationResult
                {
                    HaremRate = haremRate,
                    AltinkaynakRate = altinkaynakRate,
                    BestPrice = haremRate.BuyingPrice,
                    PreferredProvider = Provider.Harem,
                    ProvidersAgree = false,
                    PriceDifference = priceDifference,
                }
            );
        }

        // Harem failed validation, try AltinKaynak
        var altinkaynakDeviation =
            Math.Abs(altinkaynakRate.BuyingPrice - historicalAverage.Value) / historicalAverage.Value * 100;
        if (altinkaynakDeviation <= MaxDeviationPercentage)
        {
            logger.LogWarning(
                "{Provider} validated against historical avg (deviation: {Dev}%). {Rejected} rejected (deviation: {RejectedDev}%).",
                nameof(Provider.Altinkaynak),
                altinkaynakDeviation,
                nameof(Provider.Harem),
                haremDeviation
            );
            return Result.Success(
                new CurrencyValidationResult
                {
                    HaremRate = haremRate,
                    AltinkaynakRate = altinkaynakRate,
                    BestPrice = altinkaynakRate.BuyingPrice,
                    PreferredProvider = Provider.Altinkaynak,
                    ProvidersAgree = false,
                    PriceDifference = priceDifference,
                }
            );
        }

        // Both sources are anomalous
        logger.LogError(
            "Both sources anomalous! Harem deviation: {HaremDev}%, AltinKaynak deviation: {AltinDev}%",
            haremDeviation,
            altinkaynakDeviation
        );
        return Result.Failure<CurrencyValidationResult>(ExchangeRateErrors.AnomalousPriceDetected);
    }

    /// <summary>
    /// Validates a single source against historical average.
    /// Used when only one source is available.
    /// </summary>
    private Result<decimal> ValidateWithHistoricalAverage(
        decimal currentPrice,
        decimal? historicalAverage,
        string sourceName
    )
    {
        // If no historical data, accept the current price (can't validate)
        if (historicalAverage is null || historicalAverage.Value == 0)
        {
            logger.LogWarning(
                "No historical data available for validation. Using {Source} price: {Price}",
                sourceName,
                currentPrice
            );
            return Result.Success(currentPrice);
        }

        var deviationPercentage = Math.Abs(currentPrice - historicalAverage.Value) / historicalAverage.Value * 100;

        if (deviationPercentage > MaxDeviationPercentage)
        {
            logger.LogError(
                "{Source} rate anomaly detected! Current: {Current}, Historical Avg: {Avg}, Deviation: {Dev}%",
                sourceName,
                currentPrice,
                historicalAverage.Value,
                deviationPercentage
            );

            return Result.Failure<decimal>(ExchangeRateErrors.AnomalousPriceDetected);
        }

        logger.LogDebug(
            "{Source} rate validated against historical average. Current: {Current}, Avg: {Avg}, Deviation: {Dev}%",
            sourceName,
            currentPrice,
            historicalAverage.Value,
            deviationPercentage
        );

        return Result.Success(currentPrice);
    }

    /// <summary>
    /// Convenience method for getting the current validated gold (XAU) buying rate in TRY.
    /// </summary>
    public async Task<Result<decimal>> GetCurrentGoldRateAsync()
    {
        var result = await GetValidatedCurrencyRateAsync(CurrencyCode.XAU_TRY);
        return result.IsSuccess ? Result.Success(result.Value.BestPrice) : Result.Failure<decimal>(result.Error);
    }

    /// <summary>
    /// Gets the average buying price from the last hour across all providers for the specified currency.
    /// Returns null if no historical data available.
    /// </summary>
    private async Task<decimal?> GetHistoricalAverageAsync(CurrencyCode currencyCode, DateTimeOffset cutoffTime)
    {
        return await dbContext
            .ExchangeRates.Where(r => r.CurrencyCode == currencyCode && r.QueryDate >= cutoffTime)
            .AverageAsync(r => (decimal?)r.BuyingPrice);
    }
}
