using KuyumSmart.Application.Common.Extensions;
using KuyumSmart.Application.Common.Options;
using KuyumSmart.Application.Subscriptions.Common;
using KuyumSmart.Domain.Subscriptions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.Options;

namespace KuyumSmart.Infrastructure.Services.Subscriptions;

/// <summary>
/// Cached subscription status service using HybridCache (L1 in-process + optional L2 distributed).
/// </summary>
/// <remarks>
/// Cache invalidation strategy: Event-driven + midnight-boundary TTL
/// - Primary invalidation happens via SubscriptionStatusChangedEvent
/// - Events are published on: payment, upgrade, cancel, billing cycle change
/// - TTL is capped at time-until-midnight-UTC to ensure date-boundary transitions
///   (Active → Overdue, Overdue → Suspended) are picked up without event triggers
/// This ensures near-instant status updates while minimizing DB hits.
/// HybridCache provides built-in stampede protection: concurrent requests for the
/// same key coalesce into a single DB fetch whose result is shared to all callers.
/// </remarks>
public sealed partial class CachedSubscriptionStatusService(
    IApplicationDbContext dbContext,
    HybridCache cache,
    IOptions<SubscriptionOptions> subscriptionOptions,
    TimeProvider timeProvider,
    ILogger<CachedSubscriptionStatusService> logger
) : ISubscriptionStatusService
{
    private static readonly TimeSpan MaxCacheDuration = TimeSpan.FromHours(24);

    private readonly int _suspensionPeriodDays = subscriptionOptions.Value.SuspensionPeriodDays;

    public async Task<SubscriptionStatusDto> GetStatusAsync(int tenantId, CancellationToken ct = default)
    {
        var ttl = ComputeCacheTtl();
        var entryOptions = new HybridCacheEntryOptions
        {
            Expiration = ttl, // L2 TTL
            LocalCacheExpiration = ttl, // L1 TTL — must match to honour midnight-boundary eviction
        };

        return await cache.GetOrCreateAsync(
            GetCacheKey(tenantId),
            async ct2 =>
            {
                LogCacheMiss(tenantId);
                return await FetchFromDatabaseAsync(tenantId, ct2);
            },
            entryOptions,
            cancellationToken: ct
        );
    }

    public async Task InvalidateCacheAsync(int tenantId, CancellationToken ct = default)
    {
        await cache.RemoveAsync(GetCacheKey(tenantId), ct);
        LogCacheInvalidated(tenantId);
    }

    private async Task<SubscriptionStatusDto> FetchFromDatabaseAsync(int tenantId, CancellationToken ct = default)
    {
        // CRITICAL: Fetch subscription for specific tenant.
        // The unique constraint on Subscriptions(TenantId) guarantees at most 1 result.
        var subscription = await dbContext
            .Subscriptions.AsNoTracking()
            .ForTenant(tenantId, PeriodIncludeStrategy.All)
            .SingleOrDefaultAsync(ct);

        if (subscription is null)
        {
            // No active subscription
            return new SubscriptionStatusDto
            {
                Status = SubscriptionStatus.Inactive,
                AccessLevel = AccessLevel.PaymentOnly,
                Plan = SubscriptionPlan.Basic,
                DaysRemaining = null,
                IsTrial = false,
            };
        }

        var today = timeProvider.GetUtcToday();
        var snapshot = subscription.GetStatusSnapshot(_suspensionPeriodDays, today);

        return new SubscriptionStatusDto
        {
            Status = snapshot.Status,
            AccessLevel = snapshot.AccessLevel,
            Plan = subscription.Plan,
            DaysRemaining = snapshot.DaysRemaining,
            IsTrial = snapshot.IsTrial,
        };
    }

    /// <summary>
    /// Computes cache TTL as the minimum of 24 hours and time until next midnight UTC.
    /// Subscription status transitions happen at date boundaries (PeriodEnd, GracePeriodEnd),
    /// so the cache must expire by midnight to ensure fresh status computation.
    /// </summary>
    private TimeSpan ComputeCacheTtl()
    {
        var now = timeProvider.GetUtcNow();

        // Use pure DateTimeOffset arithmetic to stay in UTC throughout.
        // now.Date returns DateTime(Kind=Unspecified) which implicitly casts with local offset —
        // the following avoids that by constructing the next UTC midnight explicitly.
        var nextUtcMidnight = new DateTimeOffset(now.UtcDateTime.Date.AddDays(1), TimeSpan.Zero);
        var timeUntilMidnight = nextUtcMidnight - now;

        // Ensure at least 1 minute TTL to avoid rapid cache churn near midnight
        if (timeUntilMidnight < TimeSpan.FromMinutes(1))
            timeUntilMidnight = TimeSpan.FromMinutes(1);

        return timeUntilMidnight < MaxCacheDuration ? timeUntilMidnight : MaxCacheDuration;
    }

    private static string GetCacheKey(int tenantId) => $"subscription:status:{tenantId}";

    [LoggerMessage(LogLevel.Debug, "Cache miss for tenant {TenantId}, fetching from database")]
    private partial void LogCacheMiss(int tenantId);

    [LoggerMessage(LogLevel.Information, "Cache invalidated for tenant {TenantId}")]
    private partial void LogCacheInvalidated(int tenantId);
}
