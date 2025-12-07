using KuyumSmart.Application.Common.Interfaces;
using KuyumSmart.Application.Common.Interfaces.Messaging;
using KuyumSmart.Domain.ExchangeRates;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace KuyumSmart.Application.Admin.Health;

/// <summary>
/// Query to get system health status.
/// </summary>
public record GetHealthQuery : IQuery<HealthDto>;

/// <summary>
/// Handler for getting system health status.
/// Checks database connectivity and exchange rate provider data freshness.
/// </summary>
public class GetHealthQueryHandler(
    IApplicationDbContext dbContext,
    TimeProvider timeProvider,
    ILogger<GetHealthQueryHandler> logger
) : IQueryHandler<GetHealthQuery, HealthDto>
{
    private static readonly TimeSpan StaleThreshold = TimeSpan.FromMinutes(5);

    public async Task<Result<HealthDto>> Handle(GetHealthQuery request, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();

        try
        {
            // Execute 4 sequential queries - DbContext is NOT thread-safe, parallel queries cause concurrency issues
            // Each query uses index seek (reads only 1 row) so sequential execution is still fast (~10-20ms total)
            var haremGold = await GetCurrencyDataAsync(Provider.Harem, CurrencyCode.XAU_TRY, cancellationToken);
            var haremUsd = await GetCurrencyDataAsync(Provider.Harem, CurrencyCode.USD_TRY, cancellationToken);
            var altinkaynakGold = await GetCurrencyDataAsync(
                Provider.Altinkaynak,
                CurrencyCode.XAU_TRY,
                cancellationToken
            );
            var altinkaynakUsd = await GetCurrencyDataAsync(
                Provider.Altinkaynak,
                CurrencyCode.USD_TRY,
                cancellationToken
            );

            // Build provider statuses
            var haremStatus = new ProviderStatusDto
            {
                Gold = CreateCurrencyStatus(haremGold, now),
                Usd = CreateCurrencyStatus(haremUsd, now),
            };

            var altinkaynakStatus = new ProviderStatusDto
            {
                Gold = CreateCurrencyStatus(altinkaynakGold, now),
                Usd = CreateCurrencyStatus(altinkaynakUsd, now),
            };

            // Evaluate overall health status with three-tier assessment
            // Provider is healthy if BOTH gold and USD are fresh
            var haremHealthy =
                haremStatus.Gold.HasData
                && !haremStatus.Gold.IsStale
                && haremStatus.Usd.HasData
                && !haremStatus.Usd.IsStale;
            var altinkaynakHealthy =
                altinkaynakStatus.Gold.HasData
                && !altinkaynakStatus.Gold.IsStale
                && altinkaynakStatus.Usd.HasData
                && !altinkaynakStatus.Usd.IsStale;

            var status = (haremHealthy, altinkaynakHealthy) switch
            {
                (true, true) => HealthStatus.Healthy, // Both providers fresh
                (true, false) => HealthStatus.Degraded, // Only Harem working
                (false, true) => HealthStatus.Degraded, // Only Altinkaynak working
                (false, false) => HealthStatus.Unhealthy, // Both providers compromised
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
            logger.LogError(ex, "Health check failed: Unable to query provider status from database");

            // If database query fails, mark both providers as unhealthy (no data + stale)
            var unhealthyCurrency = new CurrencyStatusDto { HasData = false, IsStale = true };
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
    /// Gets the latest exchange rate data for a specific provider and currency.
    /// Uses OrderByDescending + FirstOrDefault for optimal index seek performance (reads only 1 row).
    /// Projects only the required fields to minimize data transfer.
    /// AsNoTracking ensures safe parallel execution on the same DbContext instance.
    /// </summary>
    private async Task<CurrencyData?> GetCurrencyDataAsync(
        Provider provider,
        CurrencyCode currencyCode,
        CancellationToken cancellationToken
    )
    {
        return await dbContext
            .ExchangeRates.AsNoTracking()
            .Where(e => e.Provider == provider && e.CurrencyCode == currencyCode)
            .OrderByDescending(e => e.QueryDate)
            .ProjectToType<CurrencyData>()
            .Select(e => new CurrencyData
            {
                QueryDate = e.QueryDate,
                BuyingPrice = e.BuyingPrice,
                SellingPrice = e.SellingPrice,
            })
            .FirstOrDefaultAsync(cancellationToken);
    }

    private static CurrencyStatusDto CreateCurrencyStatus(CurrencyData? data, DateTimeOffset now)
    {
        if (data is null)
        {
            return new CurrencyStatusDto
            {
                HasData = false,
                LastDataReceived = null,
                IsStale = false,
                BuyingPrice = null,
                SellingPrice = null,
            };
        }

        var isStale = (now - data.QueryDate) > StaleThreshold;

        return new CurrencyStatusDto
        {
            HasData = true,
            LastDataReceived = data.QueryDate,
            IsStale = isStale,
            BuyingPrice = data.BuyingPrice,
            SellingPrice = data.SellingPrice,
        };
    }

    private sealed record CurrencyData
    {
        public required DateTimeOffset QueryDate { get; init; }
        public required decimal BuyingPrice { get; init; }
        public required decimal SellingPrice { get; init; }
    }
}
