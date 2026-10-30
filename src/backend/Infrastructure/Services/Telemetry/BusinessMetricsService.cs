using System.Diagnostics.Metrics;
using KuyumSmart.Application.Common.Interfaces.Tenancy;
using KuyumSmart.Application.Common.Telemetry;
using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Subscriptions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace KuyumSmart.Infrastructure.Services.Telemetry;

/// <summary>
/// Periodically refreshes tenant- and subscription-level gauges that back
/// <c>kuyumsmart.tenants.active</c> and <c>kuyumsmart.subscriptions.status</c>.
/// Runs as a singleton <see cref="BackgroundService"/> on a 180s tick.
/// </summary>
/// <remarks>
/// ObservableGauges are registered against <see cref="KuyumSmartTelemetry.Meter"/> in the
/// constructor and read the cached snapshot on each scrape — never the database directly.
/// All status-derived counts use the domain method
/// <see cref="Subscription.GetStatusSnapshot(int, DateOnly)"/> so the metric stays consistent
/// with the dashboard and middleware computations.
/// <para>Counts across every tenant: the refresh runs in the platform scope and says so with <c>AcrossTenants()</c>,
/// which lifts the tenant filter for the included periods and payments too.</para>
/// </remarks>
public sealed class BusinessMetricsService : BackgroundService
{
    private static readonly TimeSpan RefreshInterval = TimeSpan.FromSeconds(180);

    private readonly IDataScopeRunner _scopes;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<BusinessMetricsService> _logger;
    private readonly int _suspensionPeriodDays;

    // int is read/written in a single CPU instruction — inherently thread-safe.
    // Volatile ensures the CPU reads the latest value from memory, not a stale register cache.
    private int _activeTenantCount;
    private int _activeProductCount;

    // Dictionary is modified in multiple steps; the OTel SDK may read it concurrently.
    // Concurrent read + write corrupts internal state, so a lock is required.
    private readonly Dictionary<SubscriptionStatus, int> _statusCounts = new()
    {
        [SubscriptionStatus.Active] = 0,
        [SubscriptionStatus.Overdue] = 0,
        [SubscriptionStatus.Suspended] = 0,
        [SubscriptionStatus.Inactive] = 0,
    };
    private readonly Lock _gate = new();

    public BusinessMetricsService(
        IDataScopeRunner scopes,
        TimeProvider timeProvider,
        IOptions<SubscriptionOptions> subscriptionOptions,
        ILogger<BusinessMetricsService> logger
    )
    {
        _scopes = scopes;
        _timeProvider = timeProvider;
        _logger = logger;
        _suspensionPeriodDays = subscriptionOptions.Value.SuspensionPeriodDays;

        KuyumSmartTelemetry.Meter.CreateObservableGauge(
            name: "kuyumsmart.tenants.count",
            observeValue: () => Volatile.Read(ref _activeTenantCount),
            unit: "{tenant}",
            description: "Total number of tenants (excluding soft-deleted)."
        );

        KuyumSmartTelemetry.Meter.CreateObservableGauge(
            name: "kuyumsmart.subscriptions.status",
            observeValues: ObserveSubscriptionStatus,
            unit: "{subscription}",
            description: "Subscription count grouped by computed status."
        );

        KuyumSmartTelemetry.Meter.CreateObservableGauge(
            name: "kuyumsmart.products.active",
            observeValue: () => Volatile.Read(ref _activeProductCount),
            unit: "{product}",
            description: "Number of active (non-deleted, non-archived) products across all tenants."
        );
    }

    private Measurement<int>[] ObserveSubscriptionStatus()
    {
        lock (_gate)
        {
            var measurements = new Measurement<int>[_statusCounts.Count];
            var i = 0;
            foreach (var pair in _statusCounts)
            {
                measurements[i++] = new Measurement<int>(
                    pair.Value,
                    new KeyValuePair<string, object?>(KuyumSmartTelemetry.Tags.SubscriptionStatus, pair.Key.ToString())
                );
            }
            return measurements;
        }
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // First refresh runs immediately so gauges are not zero on startup.
        await RefreshAsync(stoppingToken);

        using var timer = new PeriodicTimer(RefreshInterval);
        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                await RefreshAsync(stoppingToken);
            }
        }
        catch (OperationCanceledException)
        { /* shutdown */
        }
    }

    internal async Task RefreshAsync(CancellationToken cancellationToken)
    {
        try
        {
            await _scopes.InPlatformAsync(services => RefreshInScopeAsync(services, cancellationToken));
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "BusinessMetricsService refresh failed; gauges will retain previous values.");
            KuyumSmartTelemetry.Metrics.MetricsRefreshFailures.Add(1);
        }
    }

    private async Task RefreshInScopeAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        var dbContext = services.GetRequiredService<IApplicationDbContext>();

        var tenantCount = await dbContext.Tenants.AsNoTracking().CountAsync(cancellationToken);

        var activeProductCount = await dbContext
            .Products.AcrossTenants()
            .AsNoTracking()
            .Where(p => p.State == ProductState.Active)
            .CountAsync(cancellationToken);

        var today = DateOnly.FromDateTime(_timeProvider.GetUtcNow().UtcDateTime);

        // Cartesian explosion guard: AsSplitQuery (see plan §Future Plans #1).
        var subscriptions = await dbContext
            .Subscriptions.AcrossTenants()
            .AsNoTracking()
            .AsSplitQuery()
            .Include(s => s.Periods)
                .ThenInclude(p => p.Payments)
            .ToListAsync(cancellationToken);

        var counts = new Dictionary<SubscriptionStatus, int>
        {
            [SubscriptionStatus.Active] = 0,
            [SubscriptionStatus.Overdue] = 0,
            [SubscriptionStatus.Suspended] = 0,
            [SubscriptionStatus.Inactive] = 0,
        };

        foreach (var sub in subscriptions)
        {
            var snapshot = sub.GetStatusSnapshot(_suspensionPeriodDays, today);
            counts[snapshot.Status]++;
        }

        Volatile.Write(ref _activeTenantCount, tenantCount);
        Volatile.Write(ref _activeProductCount, activeProductCount);
        lock (_gate)
        {
            foreach (var kv in counts)
                _statusCounts[kv.Key] = kv.Value;
        }
    }
}
