using KuyumSmart.Infrastructure.Services.ExchangeRates;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Time.Testing;

namespace KuyumSmart.Tests.ExchangeRates;

/// <summary>What <c>/healthz</c> says about the rate feed watcher: reading, or not, and since when.</summary>
public class RateFeedHealthCheckTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 1, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task ARecentRead_IsHealthy()
    {
        var feed = new RateFeed();
        feed.Read(Now.AddSeconds(-1));

        Assert.Equal(HealthStatus.Healthy, (await CheckAsync(feed)).Status);
    }

    [Fact]
    public async Task BeforeTheFirstRead_ItIsDegraded()
    {
        Assert.Equal(HealthStatus.Degraded, (await CheckAsync(new RateFeed())).Status);
    }

    /// <summary>A watcher that stopped, or hangs on a read: no failure to report, just no reads.</summary>
    [Fact]
    public async Task NoReadForLongerThanAStall_IsDegraded()
    {
        var feed = new RateFeed();
        feed.Read(Now - RateFeedHealthCheck.Stalled - TimeSpan.FromSeconds(1));

        Assert.Equal(HealthStatus.Degraded, (await CheckAsync(feed)).Status);
    }

    /// <summary>The nightly purge: reads fail while the table is locked, and the check says since when.</summary>
    [Fact]
    public async Task FailingReads_AreDegradedSinceTheFirstFailure_UntilAReadLands()
    {
        var feed = new RateFeed();
        feed.Read(Now.AddSeconds(-40));
        feed.Failed(Now.AddSeconds(-30));
        feed.Failed(Now);

        var failing = await CheckAsync(feed);
        Assert.Equal(HealthStatus.Degraded, failing.Status);
        Assert.Contains($"{Now.AddSeconds(-30):u}", failing.Description);

        feed.Read(Now);
        Assert.Equal(HealthStatus.Healthy, (await CheckAsync(feed)).Status);
    }

    private static Task<HealthCheckResult> CheckAsync(RateFeed feed) =>
        new RateFeedHealthCheck(feed, new FakeTimeProvider(Now)).CheckHealthAsync(new HealthCheckContext());
}
