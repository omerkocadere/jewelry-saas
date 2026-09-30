namespace KuyumSmart.Application.Common.Interfaces;

/// <summary>
/// Application-layer caching abstraction backed by HybridCache.
/// Provides get-or-create with stampede protection, key removal, and tag-based group invalidation.
/// </summary>
/// <remarks>
/// <para>This interface intentionally exposes only the operations that the application
/// layer needs. The underlying HybridCache handles L1 (in-process) and L2 (distributed)
/// cache tiers transparently.</para>
/// <para><b>Stampede protection</b>: <see cref="GetOrCreateAsync{T}"/> deduplicates concurrent
/// requests for the same key — only one factory runs, all other concurrent callers receive
/// the same result without triggering additional factory executions.</para>
/// <para><b>Tag invalidation</b>: Pass tags when caching, then call <see cref="RemoveByTagAsync"/>
/// to logically invalidate all entries sharing that tag (e.g., "products").</para>
/// </remarks>
public interface ICacheService
{
    /// <summary>
    /// Gets a cached value or creates it using the factory. Concurrent callers for the
    /// same key share a single factory execution (stampede protection).
    /// </summary>
    /// <param name="key">Unique cache key.</param>
    /// <param name="factory">Value factory invoked on cache miss.</param>
    /// <param name="tags">Optional tags for group invalidation via <see cref="RemoveByTagAsync"/>.</param>
    /// <param name="expiration">Optional TTL override. Defaults to the globally configured expiration.</param>
    /// <param name="cancellationToken">
    /// Not honoured: neither the wait nor the factory can be cancelled. The factory runs inline on the
    /// caller's own flow — the only place the request's tenant is visible to it — and callers sharing one
    /// run must not have it cancelled by the first to leave. A cached read is one bounded query; the
    /// implementation (<c>HybridCacheService</c>) says why in full.
    /// </param>
    ValueTask<T> GetOrCreateAsync<T>(
        string key,
        Func<CancellationToken, ValueTask<T>> factory,
        IReadOnlyCollection<string>? tags = null,
        TimeSpan? expiration = null,
        CancellationToken cancellationToken = default
    );

    /// <summary>Removes a single cached entry by its exact key from all cache tiers.</summary>
    ValueTask RemoveAsync(string key, CancellationToken cancellationToken = default);

    /// <summary>
    /// Logically invalidates all cached entries associated with the given tag.
    /// Subsequent reads for those keys will trigger a fresh factory execution.
    /// </summary>
    ValueTask RemoveByTagAsync(string tag, CancellationToken cancellationToken = default);
}
