using KuyumSmart.Infrastructure.Services.Subscriptions;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace KuyumSmart.Infrastructure.Services.Caching;

internal static class CachingServiceExtensions
{
    internal static IServiceCollection AddCachingServices(this IServiceCollection services)
    {
        // HybridCache: L1 (in-process MemoryCache, managed internally) + optional L2 (IDistributedCache).
        // To enable Redis as L2 in production, call services.AddStackExchangeRedisCache() before AddHybridCache()
        // without any code changes in the application layer.
        // DefaultEntryOptions MUST be set explicitly: if left null, HybridCache sends no TTL
        // to the distributed cache (Redis), causing entries to accumulate indefinitely.
        services.AddHybridCache(options =>
        {
            options.DefaultEntryOptions = new HybridCacheEntryOptions
            {
                Expiration = TimeSpan.FromMinutes(30), // L2 (distributed) TTL
                LocalCacheExpiration = TimeSpan.FromMinutes(10), // L1 (in-process) TTL — must be ≤ L2
            };
        });

        services.TryAddSingleton<TimeProvider>(TimeProvider.System);
        services.AddSingleton<ICacheService, HybridCacheService>();

        // Subscription services (SubscriptionLimitService is in Application layer)
        services.AddScoped<ISubscriptionStatusService, CachedSubscriptionStatusService>();

        return services;
    }
}
