using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace KuyumSmart.Infrastructure.Services.ExchangeRates;

/// <summary>
/// Whether <see cref="RateFeedWatcher"/> is reading the rate table, on <c>/healthz</c>.
/// </summary>
/// <remarks>
/// Degraded, never unhealthy, and untagged — out of <c>/readyz</c> — like the label check: prices keep
/// flowing without the watcher, since every cache falls back to its own short lifetime; only the price
/// screens' instant updates wait for it. Whether the rates themselves are fresh is the platform
/// dashboard's to show, rate by rate.
/// </remarks>
internal sealed class RateFeedHealthCheck(RateFeed feed, TimeProvider time) : IHealthCheck
{
    /// <summary>Ten missed one-second reads: a watcher that has stopped or hangs, not one that is slow.</summary>
    internal static readonly TimeSpan Stalled = TimeSpan.FromSeconds(10);

    public Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default
    ) =>
        Task.FromResult(
            (feed.FailingSince, feed.LastReadAt) switch
            {
                ({ } since, _) => HealthCheckResult.Degraded($"Cannot read the rate table since {since:u}."),
                (null, null) => HealthCheckResult.Degraded("Has not read the rate table yet."),
                (null, { } last) when time.GetUtcNow() - last > Stalled => HealthCheckResult.Degraded(
                    $"Last read the rate table at {last:u}."
                ),
                _ => HealthCheckResult.Healthy($"Reading the rate table; newest rate id {feed.Version}."),
            }
        );
}
