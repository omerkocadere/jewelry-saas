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
                Usd = null, // Altinkaynak does not provide USD rates
            };

            // Evaluate overall health status
            // System is Harem-centric: Primary provider (Harem) must be healthy for system to be healthy
            // Harem is healthy if:
            //   1. Both Gold and USD data available
            //   2. Data validated (cross-provider agreement OR historical average check passed)
            //   3. Altinkaynak serves as fallback/monitoring only (Gold only - no USD)
            var haremHealthy = haremStatus.Gold.HasData && haremStatus.Usd.HasData;
            var altinkaynakHealthy = altinkaynakStatus.Gold.HasData; // Altinkaynak only provides Gold

            var status = (haremHealthy, altinkaynakHealthy) switch
            {
                (true, _) => HealthStatus.Healthy, // Harem healthy = System healthy (Altinkaynak irrelevant)
                (false, true) => HealthStatus.Degraded, // Harem down, Altinkaynak working (fallback mode)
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
        // Validation failed - both providers failed or no data
        if (result.IsFailure)
        {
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

        // Extract this provider's rate
        var rate = provider == Provider.Harem ? validation.HaremRate : validation.AltinkaynakRate;

        // This provider has no data (but validation succeeded for other provider)
        if (rate is null)
        {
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

        // This provider has validated data
        // Price difference only available if other provider also has data
        var otherRate = provider == Provider.Harem ? validation.AltinkaynakRate : validation.HaremRate;
        var hasCrossValidation = otherRate != null;

        return new CurrencyStatusDto
        {
            HasData = true,
            LastDataReceived = rate.QueryDate,
            IsStale = false, // ExchangeRateService guarantees validated data is not stale
            BuyingPrice = rate.BuyingPrice,
            SellingPrice = rate.SellingPrice,
            ErrorMessage =
                hasCrossValidation && !validation.ProvidersAgree
                    ? $"Price difference with other provider: {validation.PriceDifference:F2} TL"
                    : null,
            PriceDifference = hasCrossValidation ? validation.PriceDifference : null,
            ProvidersAgree = hasCrossValidation ? validation.ProvidersAgree : null,
        };
    }
}
