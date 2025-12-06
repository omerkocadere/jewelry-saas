using KuyumSmart.Application.Common.Interfaces;
using KuyumSmart.Application.Common.Interfaces.Messaging;
using KuyumSmart.Domain.ExchangeRates;
using Microsoft.EntityFrameworkCore;

namespace KuyumSmart.Application.Admin.Health;

/// <summary>
/// Query to get system health status.
/// </summary>
public record GetHealthQuery : IQuery<HealthDto>;

/// <summary>
/// Handler for getting system health status.
/// Checks database connectivity and exchange rate provider data freshness.
/// </summary>
public class GetHealthQueryHandler(IApplicationDbContext dbContext) : IQueryHandler<GetHealthQuery, HealthDto>
{
    private static readonly TimeSpan StaleThreshold = TimeSpan.FromMinutes(5);

    public async Task<Result<HealthDto>> Handle(GetHealthQuery request, CancellationToken cancellationToken)
    {
        var now = DateTimeOffset.Now;

        // Check provider statuses by querying database
        ProviderStatusDto haremStatus;
        ProviderStatusDto altinkaynakStatus;

        try
        {
            haremStatus = await GetProviderStatusAsync(Provider.Harem, now, cancellationToken);
            altinkaynakStatus = await GetProviderStatusAsync(Provider.Altinkaynak, now, cancellationToken);
        }
        catch
        {
            // If database query fails, mark both providers as unhealthy
            haremStatus = new ProviderStatusDto { HasData = false, IsStale = true };
            altinkaynakStatus = new ProviderStatusDto { HasData = false, IsStale = true };
        }

        // Overall health: both providers must have non-stale data
        var overallHealthy =
            haremStatus.HasData && !haremStatus.IsStale && altinkaynakStatus.HasData && !altinkaynakStatus.IsStale;

        var response = new HealthDto
        {
            Status = overallHealthy ? "Healthy" : "Degraded",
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
