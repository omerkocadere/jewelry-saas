using KuyumSmart.Infrastructure.Services.Subscriptions;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.DependencyInjection;

namespace KuyumSmart.Infrastructure.Services.Caching;

internal static class CachingServiceExtensions
{
    internal static IServiceCollection AddCachingServices(this IServiceCollection services)
    {
        // HybridCache: L1 (in-process MemoryCache, managed internally) + optional L2 (IDistributedCache)
        // Swap to services.AddStackExchangeRedisCache() in production to enable L2 distributed tier.
        // with built-in stampede protection and tag-based invalidation.
        // No separate AddMemoryCache() is needed — HybridCache manages its own L1 tier.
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

        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<ICacheService, HybridCacheService>();

        services.AddScoped<ISubscriptionStatusService, CachedSubscriptionStatusService>();

        return services;
    }
}
