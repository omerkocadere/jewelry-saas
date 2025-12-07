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

        // Check provider statuses by querying database
        ProviderStatusDto haremStatus;
        ProviderStatusDto altinkaynakStatus;

        try
        {
            haremStatus = await GetProviderStatusAsync(Provider.Harem, now, cancellationToken);
            altinkaynakStatus = await GetProviderStatusAsync(Provider.Altinkaynak, now, cancellationToken);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Health check failed: Unable to query provider status from database");
            // If database query fails, mark both providers as unhealthy (no data + stale)
            haremStatus = new ProviderStatusDto { HasData = false, IsStale = true };
            altinkaynakStatus = new ProviderStatusDto { HasData = false, IsStale = true };
        }

        // Evaluate overall health status with three-tier assessment
        var haremHealthy = haremStatus.HasData && !haremStatus.IsStale;
        var altinkaynakHealthy = altinkaynakStatus.HasData && !altinkaynakStatus.IsStale;

        var status = (haremHealthy, altinkaynakHealthy) switch
        {
            (true, true) => HealthStatus.Healthy, // Both providers fresh
            (true, false) => HealthStatus.Degraded, // Only Harem working
            (false, true) => HealthStatus.Degraded, // Only Altinkaynak working
            (false, false) => HealthStatus.Unhealthy, // Both providers compromised
        };

        var response = new HealthDto
        {
            Status = status,
            Timestamp = now,
            Harem = haremStatus,
            Altinkaynak = altinkaynakStatus,
        };

        return Result.Success(response);
    }

    private async Task<ProviderStatusDto> GetProviderStatusAsync(
        Provider provider,
        DateTimeOffset now,
        CancellationToken cancellationToken
    )
    {
        // Get the most recent QueryDate for this provider
        var lastQueryDate = await dbContext
            .ExchangeRates.Where(e => e.Provider == provider)
            .MaxAsync(e => (DateTimeOffset?)e.QueryDate, cancellationToken);

        var hasData = lastQueryDate.HasValue;
        var isStale = hasData && (now - lastQueryDate.Value) > StaleThreshold;

        return new ProviderStatusDto
        {
            HasData = hasData,
            LastDataReceived = lastQueryDate,
            IsStale = isStale,
        };
    }
}
