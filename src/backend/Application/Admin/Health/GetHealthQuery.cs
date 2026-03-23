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
/// - Call ExchangeRateService.ValidateExchangeRateAsync() for each currency
/// - Map validation results to health status for both providers
///
/// Does NOT perform:
/// - Price validation (ExchangeRateService does this)
/// - Staleness detection (ExchangeRateService does this)
/// - Anomaly detection (ExchangeRateService does this)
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

        var emptyValidation = new CurrencyValidationResult
        {
            HaremRate = null,
            AltinkaynakRate = null,
            HaremStatus = ProviderStatus.Missing,
            AltinkaynakStatus = ProviderStatus.Missing,
            IsValidForOperations = false,
            Price = null,
            PreferredProvider = Provider.None,
            FallbackModeEnabled = false,
            RejectionReason = "Service unavailable",
        };

        try
        {
            // Get validated rates for both currencies
            // ExchangeRateService handles cross-provider validation + anomaly detection
            var goldResult = await exchangeRateService.ValidateExchangeRateAsync(
                CurrencyCode.XAU_TRY,
                cancellationToken
            );
            var usdResult = await exchangeRateService.ValidateExchangeRateAsync(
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
                _ => HealthStatus.Healthy, // Gold operational with primary provider
            };

            return Result.Success(
                new HealthDto
                {
                    Status = status,
                    Timestamp = now,
                    Gold = goldValidation ?? emptyValidation,
                    Usd = usdValidation,
                }
            );
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Health check failed: Unexpected error during exchange rate validation");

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
