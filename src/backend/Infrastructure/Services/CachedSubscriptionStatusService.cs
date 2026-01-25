using System.Text.Json;
using KuyumSmart.Application.Common.Interfaces;
using KuyumSmart.Application.Common.Options;
using KuyumSmart.Application.Subscriptions.Common;
using KuyumSmart.Domain.Subscriptions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Options;

namespace KuyumSmart.Infrastructure.Services;

/// <summary>
/// Cached subscription status service using IDistributedCache
/// Uses distributed memory cache in development, Redis-ready for production
/// </summary>
/// <remarks>
/// Cache invalidation strategy: Event-driven only (not time-based)
/// - Cache duration is set to 24 hours as a safety fallback
/// - Primary invalidation happens via SubscriptionStatusChangedEvent
/// - Events are published on: payment, upgrade, cancel, billing cycle change
/// This ensures near-instant status updates while minimizing DB hits
/// </remarks>
public sealed class CachedSubscriptionStatusService(
    IApplicationDbContext dbContext,
    IDistributedCache cache,
    IOptions<SubscriptionOptions> subscriptionOptions,
    ILogger<CachedSubscriptionStatusService> logger
) : ISubscriptionStatusService
{
    // Cache duration: 24h as safety fallback (primary invalidation is event-driven)
    private static readonly TimeSpan CacheDuration = TimeSpan.FromHours(24);
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    private readonly int _suspensionPeriodDays = subscriptionOptions.Value.SuspensionPeriodDays;

    public async Task<SubscriptionStatusDto> GetStatusAsync(int tenantId)
    {
        var cacheKey = GetCacheKey(tenantId);

        try
        {
            // Try to get from cache
            var cachedBytes = await cache.GetAsync(cacheKey);
            if (cachedBytes is { Length: > 0 })
            {
                var cachedInfo = JsonSerializer.Deserialize<SubscriptionStatusDto>(cachedBytes, JsonOptions);
                if (cachedInfo is not null)
                {
                    logger.LogDebug("Cache hit for tenant {TenantId}", tenantId);
                    return cachedInfo;
                }
            }
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Cache read failed for tenant {TenantId}. Falling back to Database.", tenantId);
        }

        logger.LogDebug("Cache miss for tenant {TenantId}, fetching from database", tenantId);
        var info = await FetchFromDatabaseAsync(tenantId);

        try
        {
            await SetCacheAsync(cacheKey, info);
        }
        catch (Exception ex)
        {
            // Cache write failures are not considered critical.
            logger.LogWarning(ex, "Failed to update cache for tenant {TenantId}", tenantId);
        }

        return info;
    }

    public async Task InvalidateCacheAsync(int tenantId)
    {
        var cacheKey = GetCacheKey(tenantId);
        await cache.RemoveAsync(cacheKey);
        logger.LogInformation("Cache invalidated for tenant {TenantId}", tenantId);
    }

    private async Task<SubscriptionStatusDto> FetchFromDatabaseAsync(int tenantId)
    {
        // CRITICAL: Fetch ACTIVE subscription for specific tenant
        // Database constraint IX_Subscriptions_TenantId_Active guarantees max 1 result
        var subscription = await dbContext
            .Subscriptions.AsNoTracking()
            .WhereActiveTenant(tenantId, PeriodIncludeStrategy.All)
            .SingleOrDefaultAsync();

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

        var snapshot = subscription.GetStatusSnapshot(suspensionBufferDays: _suspensionPeriodDays);

        return new SubscriptionStatusDto
        {
            Status = snapshot.Status,
            AccessLevel = snapshot.AccessLevel,
            Plan = subscription.Plan,
            DaysRemaining = snapshot.DaysRemaining,
            IsTrial = snapshot.IsTrial,
        };
    }

    private async Task SetCacheAsync(string key, SubscriptionStatusDto info)
    {
        try
        {
            var bytes = JsonSerializer.SerializeToUtf8Bytes(info, JsonOptions);
            var options = new DistributedCacheEntryOptions { AbsoluteExpirationRelativeToNow = CacheDuration };

            await cache.SetAsync(key, bytes, options);
            logger.LogDebug("Cached subscription status with key {CacheKey}", key);
        }
        catch (Exception ex)
        {
            // Don't throw on cache write errors
            logger.LogWarning(ex, "Failed to cache subscription status for key {CacheKey}", key);
        }
    }

    private static string GetCacheKey(int tenantId) => $"subscription:status:{tenantId}";
}
