using KuyumSmart.Domain.ExchangeRates;

namespace KuyumSmart.Application.Admin.Health;

/// <summary>
/// Query to get system health status.
/// </summary>
public record GetHealthQuery : IQuery<HealthDto>;

/// <summary>
/// Handler for getting system health status.
/// Delegates all validation logic to ExchangeRateService and reports results.
///
/// Responsibilities:
/// - Call ExchangeRateService.GetValidatedCurrencyRateAsync() for each currency
/// - Map validation results to health status for both providers
/// - Report cross-provider validation status (price agreement)
///
/// Does NOT perform:
/// - Price validation (ExchangeRateService does this)
/// - Staleness detection (ExchangeRateService does this)
/// - Anomaly detection (ExchangeRateService does this)
/// - Cross-provider comparison (ExchangeRateService does this)
/// </summary>
public class GetHealthQueryHandler(
    IExchangeRateService exchangeRateService,
    TimeProvider timeProvider,
    ILogger<GetHealthQueryHandler> logger
) : IQueryHandler<GetHealthQuery, HealthDto>
{
    public async Task<Result<HealthDto>> Handle(GetHealthQuery request, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();

        try
        {
            // Get validated rates for both currencies
            // ExchangeRateService handles cross-provider validation + anomaly detection
            var goldResult = await exchangeRateService.GetValidatedCurrencyRateAsync(
                CurrencyCode.XAU_TRY,
                cancellationToken
            );
            var usdResult = await exchangeRateService.GetValidatedCurrencyRateAsync(
                CurrencyCode.USD_TRY,
                cancellationToken
            );

            // Build provider statuses from validation results
            var haremStatus = new ProviderStatusDto
            {
                Gold = CreateCurrencyStatus(goldResult, Provider.Harem),
                Usd = CreateCurrencyStatus(usdResult, Provider.Harem),
            };

            var altinkaynakStatus = new ProviderStatusDto
            {
                Gold = CreateCurrencyStatus(goldResult, Provider.Altinkaynak),
                Usd = CreateCurrencyStatus(usdResult, Provider.Altinkaynak),
            };

            // Evaluate overall health status
            // Provider is healthy if BOTH gold and USD rates are available and validated
            var haremHealthy = haremStatus.Gold.HasData && haremStatus.Usd.HasData;
            var altinkaynakHealthy = altinkaynakStatus.Gold.HasData && altinkaynakStatus.Usd.HasData;

            var status = (haremHealthy, altinkaynakHealthy) switch
            {
                (true, true) => HealthStatus.Healthy, // Both providers validated
                (true, false) => HealthStatus.Degraded, // Only Harem working
                (false, true) => HealthStatus.Degraded, // Only Altinkaynak working
                (false, false) => HealthStatus.Unhealthy, // Both providers failed
            };

            return Result.Success(
                new HealthDto
                {
                    Status = status,
                    Timestamp = now,
                    Harem = haremStatus,
                    Altinkaynak = altinkaynakStatus,
                }
            );
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Health check failed: Unexpected error during exchange rate validation");

            // If service call fails, mark both providers as unhealthy
            var unhealthyCurrency = new CurrencyStatusDto
            {
                HasData = false,
                IsStale = true,
                ErrorMessage = "Service unavailable",
            };
            return Result.Success(
                new HealthDto
                {
                    Status = HealthStatus.Unhealthy,
                    Timestamp = now,
                    Harem = new ProviderStatusDto { Gold = unhealthyCurrency, Usd = unhealthyCurrency },
                    Altinkaynak = new ProviderStatusDto { Gold = unhealthyCurrency, Usd = unhealthyCurrency },
                }
            );
        }
    }

    /// <summary>
    /// Maps CurrencyValidationResult to CurrencyStatusDto for a specific provider.
    /// Extracts provider-specific rate from validation result.
    /// </summary>
    private static CurrencyStatusDto CreateCurrencyStatus(Result<CurrencyValidationResult> result, Provider provider)
    {
        if (result.IsFailure)
        {
            // Validation failed for both providers
            return new CurrencyStatusDto
            {
                HasData = false,
                LastDataReceived = null,
                IsStale = true,
                BuyingPrice = null,
                SellingPrice = null,
                ErrorMessage = result.Error.Description,
                PriceDifference = null,
                ProvidersAgree = null,
            };
        }

        var validation = result.Value;

        // Extract rate for the specified provider
        var rate = provider == Provider.Harem ? validation.HaremRate : validation.AltinkaynakRate;

        if (rate is null)
        {
            // This provider has no data (but the other provider might be working)
            return new CurrencyStatusDto
            {
                HasData = false,
                LastDataReceived = null,
                IsStale = true,
                BuyingPrice = null,
                SellingPrice = null,
                ErrorMessage = "No data from this provider",
                PriceDifference = null,
                ProvidersAgree = null,
            };
        }

        // Check if the other provider has data for price difference calculation
        var otherRate = provider == Provider.Harem ? validation.AltinkaynakRate : validation.HaremRate;
        var priceDifference = otherRate != null ? validation.PriceDifference : null;
        var providersAgree = otherRate != null ? validation.ProvidersAgree : (bool?)null;

        // Provider has validated data
        return new CurrencyStatusDto
        {
            HasData = true,
            LastDataReceived = rate.QueryDate,
            IsStale = false, // If ExchangeRateService returned success, data is validated
            BuyingPrice = rate.BuyingPrice,
            SellingPrice = rate.SellingPrice,
            ErrorMessage = validation.ProvidersAgree
                ? null
                : $"Price difference with other provider: {validation.PriceDifference:F2} TL",
            PriceDifference = priceDifference,
            ProvidersAgree = providersAgree,
        };
    }
}
