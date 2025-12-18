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

            // Extract validation results (always Success now)
            var goldValidation = goldResult.IsSuccess ? goldResult.Value : null;
            var usdValidation = usdResult.IsSuccess ? usdResult.Value : null;

            // Evaluate overall health status based on operational validity
            // System is gold-centric: Gold must be valid for operations
            // Healthy = Gold is valid and preferred provider is Harem (primary)
            // Degraded = Gold is valid but preferred provider is Altinkaynak (fallback)
            // Unhealthy = Gold is not valid for operations
            var goldValid = goldValidation?.IsValidForOperations ?? false;

            var status = goldValid switch
            {
                false => HealthStatus.Unhealthy, // Gold not operational
                true when goldValidation!.PreferredProvider == Provider.Altinkaynak => HealthStatus.Degraded, // Using fallback provider
                true => HealthStatus.Healthy, // Gold operational with primary provider
            };

            return Result.Success(
                new HealthDto
                {
                    Status = status,
                    Timestamp = now,
                    Gold = goldValidation!,
                    Usd = usdValidation,
                }
            );
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Health check failed: Unexpected error during exchange rate validation");

            // If service call fails, return empty validation results
            var emptyValidation = new CurrencyValidationResult
            {
                HaremRate = null,
                AltinkaynakRate = null,
                HaremStatus = ProviderStatus.Missing,
                AltinkaynakStatus = ProviderStatus.Missing,
                IsValidForOperations = false,
                BestPrice = null,
                PreferredProvider = Provider.None,
                ProvidersAgree = false,
                PriceDifference = null,
                FallbackModeEnabled = false,
                RejectionReason = "Service unavailable",
            };

            return Result.Success(
                new HealthDto
                {
                    Status = HealthStatus.Unhealthy,
                    Timestamp = now,
                    Gold = emptyValidation,
                    Usd = null,
                }
            );
        }
    }
}
