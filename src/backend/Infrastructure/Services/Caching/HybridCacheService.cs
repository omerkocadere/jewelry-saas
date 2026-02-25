using KuyumSmart.Application.Common.Interfaces;
using Microsoft.Extensions.Caching.Hybrid;

namespace KuyumSmart.Infrastructure.Services.Caching;

/// <summary>
/// <see cref="ICacheService"/> implementation backed by <see cref="HybridCache"/>.
/// </summary>
/// <remarks>
/// <para><b>L1 (in-process)</b>: HybridCache keeps a built-in MemoryCache for fast reads.
/// No separate <c>AddMemoryCache()</c> registration is needed.</para>
/// <para><b>L2 (distributed)</b>: If an <c>IDistributedCache</c> is registered (e.g.,
/// <c>AddStackExchangeRedisCache()</c>), HybridCache uses it automatically as the
/// secondary tier — no code changes required.</para>
/// <para><b>Stampede protection</b>: <see cref="GetOrCreateAsync{T}"/> deduplicates
/// concurrent factory calls for the same key.</para>
/// <para><b>Tag-based invalidation</b>: Tags are stored alongside entries and
/// <see cref="RemoveByTagAsync"/> logically marks matching entries as expired.
/// This works across both L1 and L2 tiers.</para>
/// </remarks>
public sealed class HybridCacheService(HybridCache hybridCache) : ICacheService
{
    /// <inheritdoc />
    public async ValueTask<T> GetOrCreateAsync<T>(
        string key,
        Func<CancellationToken, ValueTask<T>> factory,
        IReadOnlyCollection<string>? tags = null,
        TimeSpan? expiration = null,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        ArgumentNullException.ThrowIfNull(factory);

        // Expiration     = L2 (distributed cache) TTL.
        // LocalCacheExpiration = L1 (in-process) TTL — must always be ≤ L2 TTL.
        // If L1 TTL > L2 TTL, L2 would expire while L1 still serves stale data.
        // Capping L1 at 10 min ensures it refreshes from L2 before L2 itself expires.
        HybridCacheEntryOptions? options = expiration is { } ttl
            ? new HybridCacheEntryOptions
            {
                Expiration = ttl,
                LocalCacheExpiration = TimeSpan.FromMinutes(Math.Min(ttl.TotalMinutes, 10)),
            }
            : null;

        return await hybridCache.GetOrCreateAsync(key, factory, options, tags, cancellationToken);
    }

    /// <inheritdoc />
    public ValueTask RemoveAsync(string key, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        return hybridCache.RemoveAsync(key, cancellationToken);
    }

    /// <inheritdoc />
    public ValueTask RemoveByTagAsync(string tag, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tag);
        return hybridCache.RemoveByTagAsync(tag, cancellationToken);
    }
}
