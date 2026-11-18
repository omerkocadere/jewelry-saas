using KuyumSmart.Application.Common.Interfaces.Tenancy;
using KuyumSmart.Application.Subscriptions.Common;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.DependencyInjection;

namespace KuyumSmart.Infrastructure.Services.Subscriptions;

/// <summary>
/// Cached subscription status service using HybridCache (L1 in-process + optional L2 distributed).
/// </summary>
/// <remarks>
/// <para>Cache invalidation strategy: Event-driven + midnight-boundary TTL
/// - Primary invalidation happens via SubscriptionStatusChangedEvent
/// - Events are published on: payment, upgrade, cancel, billing cycle change
/// - TTL is capped at time-until-midnight-UTC to ensure date-boundary transitions
///   (Active → Overdue, Overdue → Suspended) are picked up without event triggers
/// This ensures near-instant status updates while minimizing DB hits.
/// HybridCache provides built-in stampede protection: concurrent requests for the
/// same key coalesce into a single DB fetch whose result is shared to all callers.</para>
///
/// <para><b>Read in the tenant's own scope, whoever asks.</b> The entry is the tenant's, and the subscription gate and
/// the module gate read it for the tenant's own users. Callers in other scopes ask too — the platform's screens, a
/// background job — and a fetch through such a caller's filter would read no subscription and cache the tenant as
/// inactive, locking its users out until midnight. So the fetch opens a scope
/// of its own in the tenant it is asked about (<see cref="IDataScopeRunner"/>), and the answer is the same for
/// everyone.</para>
/// </remarks>
public sealed partial class CachedSubscriptionStatusService(
    IDataScopeRunner scopes,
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
        ct.ThrowIfCancellationRequested();

        var ttl = ComputeCacheTtl();
        var entryOptions = new HybridCacheEntryOptions
        {
            Expiration = ttl, // L2 TTL
            LocalCacheExpiration = ttl, // L1 TTL — must match to honour midnight-boundary eviction
        };

        // CancellationToken.None to the load: callers asking for the same tenant at once share one load, and the first
        // one walking away must not cancel the read the others are waiting on. None to HybridCache too, so a caller
        // waits the load out rather than leave it running behind it — two single-row reads, in a scope of its own.
        return await cache.GetOrCreateAsync(
            GetCacheKey(tenantId),
            async _ =>
            {
                LogCacheMiss(tenantId);
                return await scopes.InTenantAsync(
                    tenantId,
                    tenant =>
                        FetchFromDatabaseAsync(
                            tenant.GetRequiredService<IApplicationDbContext>(),
                            tenantId,
                            CancellationToken.None
                        )
                );
            },
            entryOptions,
            tags: [CacheTags.All, CacheTags.SubscriptionStatus],
            cancellationToken: CancellationToken.None
        );
    }

    public async Task InvalidateCacheAsync(int tenantId, CancellationToken ct = default)
    {
        await cache.RemoveAsync(GetCacheKey(tenantId), ct);
        LogCacheInvalidated(tenantId);
    }

    /// <param name="tenant">A context in <paramref name="tenantId"/>'s own scope.</param>
    private async Task<SubscriptionStatusDto> FetchFromDatabaseAsync(
        IApplicationDbContext tenant,
        int tenantId,
        CancellationToken ct
    )
    {
        // Queries run sequentially — EF Core DbContext does not support concurrent async operations
        // on the same instance. Parallelism here would cause "second operation started" exceptions.
        // Cache miss is a rare event (only on cold start or explicit invalidation), so the
        // sequential overhead is negligible.
        var isVip = await tenant
            .Tenants.AsNoTracking()
            .Where(t => t.Id == tenantId)
            .Select(t => t.IsVip)
            .SingleOrDefaultAsync(ct);

        // The unique constraint on Subscriptions(TenantId) guarantees at most 1 result.
        var subscription = await tenant
            .Subscriptions.AsNoTracking()
            .ForTenant(tenantId, PeriodIncludeStrategy.All)
            .SingleOrDefaultAsync(ct);

        return SubscriptionStatusDto.Of(subscription, _suspensionPeriodDays, timeProvider.GetUtcToday(), isVip);
    }

    /// <summary>
    /// Computes cache TTL as the minimum of 24 hours and time until next midnight UTC.
    /// Subscription status transitions happen at date boundaries (PeriodEnd, GracePeriodEnd),
    /// so the cache must expire by midnight to ensure fresh status computation.
    /// </summary>
    /// <remarks>
    /// WARNING: Do NOT use <c>now.Date</c> or <c>now.LocalDateTime.Date</c> here.
    /// <c>DateTimeOffset.Date</c> returns <c>DateTime(Kind=Unspecified)</c> which implicitly
    /// applies the local server offset — this causes cache churn at the wrong time on non-UTC hosts.
    /// Always construct next midnight via <c>now.UtcDateTime.Date.AddDays(1)</c> with explicit
    /// <c>TimeSpan.Zero</c> offset to stay in pure UTC.
    /// </remarks>
    private TimeSpan ComputeCacheTtl()
    {
        var now = timeProvider.GetUtcNow();
        var timeUntilMidnight = new DateTimeOffset(now.UtcDateTime.Date.AddDays(1), TimeSpan.Zero) - now;
        // Clamp between 1 min and 24h.
        // Floor = 1 min: defensive safety net — if a request arrives at exactly 00:00:00.000
        // then timeUntilMidnight == 0, and a TTL of 0 is undefined behaviour in HybridCache
        // (may mean "never cache"). Clock drift or a leap-second adjustment could also produce
        // a slightly negative value. The floor keeps TTL valid in all edge cases.
        // Note: there is NO cache-miss storm risk here — a short TTL just before midnight means
        // one DB hit when the cache expires, after which the new day's TTL is ~24 hours.
        // Ceiling = 24h: prevents unexpectedly long TTLs when clock drift or leap-second
        // adjustments make timeUntilMidnight temporarily exceed one day.
        return TimeSpan.FromTicks(
            Math.Clamp(timeUntilMidnight.Ticks, TimeSpan.FromMinutes(1).Ticks, MaxCacheDuration.Ticks)
        );
    }

    private static string GetCacheKey(int tenantId) => $"subscription:status:{tenantId}";

    [LoggerMessage(LogLevel.Debug, "Cache miss for tenant {TenantId}, fetching from database")]
    private partial void LogCacheMiss(int tenantId);

    [LoggerMessage(LogLevel.Information, "Cache invalidated for tenant {TenantId}")]
    private partial void LogCacheInvalidated(int tenantId);
}
