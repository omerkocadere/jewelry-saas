using KuyumSmart.Application.Common.Interfaces;
using KuyumSmart.Domain.ExchangeRates;
using Microsoft.EntityFrameworkCore;

namespace KuyumSmart.Infrastructure.Services;

/// <summary>
/// Service for retrieving current exchange rates with validation.
/// Implements the business logic previously in V_Rates SQL view.
/// </summary>
public class ExchangeRateService(IApplicationDbContext dbContext, TimeProvider timeProvider) : IExchangeRateService
{
    /// <summary>
    /// Maximum allowed price difference between Harem and AltinKaynak sources.
    /// If exceeded, rates are considered unreliable.
    /// </summary>
    private const decimal MaxPriceDifferenceThreshold = 20m;

    /// <summary>
    /// Maximum age of rate data in minutes before it's considered stale.
    /// </summary>
    private const int MaxStaleMinutes = 15;

    /// <inheritdoc />
    public async Task<Result<decimal>> GetCurrentGoldRateAsync(CancellationToken cancellationToken = default)
    {
        // Get the latest XAU rate from Harem (primary source)
        var haremRate = await GetLatestRateAsync(Provider.Harem, CurrencyCode.XAU_TRY, cancellationToken);

        if (haremRate is null)
        {
            return Result.Failure<decimal>(ExchangeRateErrors.RatesUnavailable);
        }

        // Get the latest XAU rate from AltinKaynak (validation source)
        var altinkaynakRate = await GetLatestRateAsync(Provider.Altinkaynak, CurrencyCode.XAU_TRY, cancellationToken);

        // Validate price difference between sources
        if (altinkaynakRate is not null)
        {
            var priceDifference = Math.Abs(haremRate.BuyingPrice - altinkaynakRate.BuyingPrice);

            if (priceDifference > MaxPriceDifferenceThreshold)
            {
                return Result.Failure<decimal>(ExchangeRateErrors.PriceDifferenceTooHigh);
            }
        }

        // Validate data freshness
        var now = timeProvider.GetUtcNow();
        var dataAge = now - haremRate.QueryDate;
        if (dataAge.TotalMinutes > MaxStaleMinutes)
        {
            return Result.Failure<decimal>(ExchangeRateErrors.RatesStale);
        }

        return Result.Success(haremRate.BuyingPrice);
    }

    /// <summary>
    /// Gets the latest exchange rate for the specified provider and currency.
    /// </summary>
    private async Task<ExchangeRate?> GetLatestRateAsync(
        Provider provider,
        CurrencyCode currencyCode,
        CancellationToken cancellationToken
    )
    {
        return await dbContext
            .ExchangeRates.Where(r => r.Provider == provider && r.CurrencyCode == currencyCode)
            .OrderByDescending(r => r.QueryDate)
            .FirstOrDefaultAsync(cancellationToken);
    }
}
