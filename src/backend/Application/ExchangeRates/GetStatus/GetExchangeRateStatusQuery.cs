using KuyumSmart.Application.Common.Interfaces.Authentication;
using KuyumSmart.Domain.ExchangeRates;

namespace KuyumSmart.Application.ExchangeRates.GetStatus;

/// <summary>
/// Returns a unified exchange rate snapshot for both the product-list status bar and the
/// SuperAdmin dashboard.
///
/// Deviation fields (HaremDeviationPercent, AltinkaynakDeviationPercent) and raw provider
/// rates are only populated for SuperAdmin callers.
///
/// ExchangeRateService is request-scoped with a shared snapshot cache — the snapshot is
/// loaded once on the first GetRateStatusAsync call; subsequent calls are in-memory.
/// </summary>
public record GetExchangeRateStatusQuery : IQuery<ExchangeRateStatusDto>;

public class GetExchangeRateStatusQueryHandler(
    IExchangeRateService exchangeRateService,
    ICurrentUser currentUser,
    TimeProvider timeProvider,
    ILogger<GetExchangeRateStatusQueryHandler> logger
) : IQueryHandler<GetExchangeRateStatusQuery, ExchangeRateStatusDto>
{
    public async Task<Result<ExchangeRateStatusDto>> Handle(
        GetExchangeRateStatusQuery request,
        CancellationToken cancellationToken
    )
    {
        var now = timeProvider.GetUtcNow();
        var isSuperAdmin = currentUser.IsSuperAdmin;

        try
        {
            var goldTryResult = await exchangeRateService.GetRateStatusAsync(CurrencyCode.XAU_TRY, cancellationToken);
            var silverTryResult = await exchangeRateService.GetRateStatusAsync(CurrencyCode.XAG_TRY, cancellationToken);
            var usdTryResult = await exchangeRateService.GetRateStatusAsync(CurrencyCode.USD_TRY, cancellationToken);
            var eurTryResult = await exchangeRateService.GetRateStatusAsync(CurrencyCode.EUR_TRY, cancellationToken);

            // Gold-centric health: gold drives all jewelry pricing so it is the primary signal.
            var gold = goldTryResult.Value;
            var status = gold switch
            {
                { Price: null } => HealthStatus.Unhealthy,
                { IsFallback: true } => HealthStatus.Degraded,
                _ => HealthStatus.Healthy,
            };

            RateItem Mask(RateItem item) =>
                isSuperAdmin ? item : item with { Harem = ProviderInfo.Empty, Altinkaynak = ProviderInfo.Empty };

            return Result.Success(
                new ExchangeRateStatusDto
                {
                    Status = status,
                    Timestamp = now,
                    GoldTry = Mask(goldTryResult.Value),
                    SilverTry = Mask(silverTryResult.Value),
                    UsdTry = Mask(usdTryResult.Value),
                    EurTry = Mask(eurTryResult.Value),
                }
            );
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Exchange rate status check failed");
            return Result.Success(
                new ExchangeRateStatusDto
                {
                    Status = HealthStatus.Unhealthy,
                    Timestamp = now,
                    GoldTry = RateItem.Unavailable,
                    SilverTry = RateItem.Unavailable,
                    UsdTry = RateItem.Unavailable,
                    EurTry = RateItem.Unavailable,
                }
            );
        }
    }
}
