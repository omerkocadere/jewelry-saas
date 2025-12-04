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
    public async Task<Result<decimal>> GetCurrentGoldRateAsync(CancellationToken cancellationToken = default)
    {
        var now = timeProvider.GetUtcNow();

        // In development environment, stale check is disabled (test data may be outdated)
        var freshnessThreshold = hostEnvironment.IsDevelopment()
            ? DateTimeOffset.MinValue
            : now.AddMinutes(-MaxStaleMinutes);

        var historicalCutoff = now.AddHours(-HistoricalAverageHours);

        // Single query: Get latest fresh rate per provider
        // Index: (Provider, CurrencyCode, QueryDate) - seeks directly to recent data
        // 15 min window with 3 sec intervals = max ~600 rows scanned, returns 2 rows
        var latestRates = await dbContext
            .ExchangeRates.Where(r => r.CurrencyCode == CurrencyCode.XAU_TRY && r.QueryDate >= freshnessThreshold)
            .GroupBy(r => r.Provider)
            .Select(g => g.OrderByDescending(r => r.QueryDate).First())
            .ToListAsync(cancellationToken);

        var haremRate = latestRates.FirstOrDefault(r => r.Provider == Provider.Harem);
        var altinkaynakRate = latestRates.FirstOrDefault(r => r.Provider == Provider.Altinkaynak);

        // No fresh data from any source
        if (haremRate is null && altinkaynakRate is null)
        {
            logger.LogError("No fresh exchange rate data available (threshold: {Threshold})", freshnessThreshold);
            return Result.Failure<decimal>(ExchangeRateErrors.RatesStale);
        }

        // Get historical average for anomaly detection
        // Index: (CurrencyCode, QueryDate) - 1 hour = ~2400 rows for AVG (fast)
        var historicalAverage = await GetHistoricalAverageAsync(historicalCutoff, cancellationToken);

        // Case 1: Both sources available - cross-validate
        if (haremRate is not null && altinkaynakRate is not null)
        {
            return ValidateWithBothSources(haremRate, altinkaynakRate, historicalAverage);
        }

        // Case 2: Only Harem available - validate against historical average
        if (haremRate is not null)
        {
            return ValidateWithHistoricalAverage(haremRate.BuyingPrice, historicalAverage, nameof(Provider.Harem));
        }

        // Case 3: Only AltinKaynak available (Harem is down) - use as fallback
        logger.LogWarning(
            "{Provider} unavailable, falling back to {Fallback}",
            nameof(Provider.Harem),
            nameof(Provider.Altinkaynak)
        );
        return ValidateWithHistoricalAverage(
            altinkaynakRate!.BuyingPrice,
            historicalAverage,
            nameof(Provider.Altinkaynak)
        );
    }

    /// <summary>
    /// Validates when both sources are available.
    /// If they agree (diff ≤ threshold), use Harem.
    /// If they disagree, prefer Harem if it's within historical tolerance, otherwise try AltinKaynak.
    /// </summary>
    private Result<decimal> ValidateWithBothSources(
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

            return Result.Success(haremRate.BuyingPrice);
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
            return Result.Failure<decimal>(ExchangeRateErrors.PriceDifferenceTooHigh);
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
            return Result.Success(haremRate.BuyingPrice);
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
            return Result.Success(altinkaynakRate.BuyingPrice);
        }

        // Both sources are anomalous
        logger.LogError(
            "Both sources anomalous! Harem deviation: {HaremDev}%, AltinKaynak deviation: {AltinDev}%",
            haremDeviation,
            altinkaynakDeviation
        );
        return Result.Failure<decimal>(ExchangeRateErrors.AnomalousPriceDetected);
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
    /// Gets the average XAU buying price from the last hour across all providers.
    /// Returns null if no historical data available.
    /// </summary>
    private async Task<decimal?> GetHistoricalAverageAsync(
        DateTimeOffset cutoffTime,
        CancellationToken cancellationToken
    )
    {
        return await dbContext
            .ExchangeRates.Where(r => r.CurrencyCode == CurrencyCode.XAU_TRY && r.QueryDate >= cutoffTime)
            .AverageAsync(r => (decimal?)r.BuyingPrice, cancellationToken);
    }
}
