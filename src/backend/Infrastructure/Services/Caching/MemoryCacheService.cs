using System.Collections.Concurrent;
using KuyumSmart.Application.Common.Interfaces;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

namespace KuyumSmart.Infrastructure.Services.Caching;

public sealed class MemoryCacheService(IMemoryCache memoryCache, IOptions<CacheOptions> cacheOptions) : ICacheService
{
    private readonly ConcurrentDictionary<string, byte> _keyTracker = new();

    private readonly ConcurrentDictionary<string, long> _versionTracker = new();

    private readonly TimeSpan _defaultExpiration = cacheOptions.Value.DefaultTimeout;

    public ValueTask<T?> GetAsync<T>(string key, CancellationToken cancellationToken = default)
        where T : class
    {
        var cached = memoryCache.Get<T>(key);
        return ValueTask.FromResult(cached);
    }

    public async ValueTask<T> GetOrCreateAsync<T>(
        string key,
        Func<Task<T>> factory,
        TimeSpan? expiration = null,
        CancellationToken cancellationToken = default
    )
        where T : class
    {
        var cached = memoryCache.Get<T>(key);
        if (cached is not null)
        {
            return cached;
        }

        var value = await factory();
        if (value is not null)
        {
            await SetAsync(key, value, expiration, cancellationToken);
        }

        return value ?? throw new InvalidOperationException($"Factory method returned null for key: {key}");
    }

    public ValueTask SetAsync<T>(
        string key,
        T value,
        TimeSpan? expiration = null,
        CancellationToken cancellationToken = default
    )
        where T : class
    {
        var options = new MemoryCacheEntryOptions
        {
            AbsoluteExpirationRelativeToNow = expiration ?? _defaultExpiration,
            SlidingExpiration = TimeSpan.FromMinutes(10), // Sliding expiration of 10 minutes
            Priority = CacheItemPriority.Normal,
        };

        options.RegisterPostEvictionCallback(
            (cacheKey, cacheValue, evictionReason, state) =>
            {
                _keyTracker.TryRemove(cacheKey.ToString()!, out _);
            }
        );

        memoryCache.Set(key, value, options);
        _keyTracker.TryAdd(key, 0);

        return ValueTask.CompletedTask;
    }

    public ValueTask RemoveAsync(string key, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);

        memoryCache.Remove(key);
        _keyTracker.TryRemove(key, out _);

        return ValueTask.CompletedTask;
    }

    public ValueTask RemoveByPrefixAsync(string prefix, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(prefix);

        var keysToRemove = _keyTracker
            .Keys.Where(key => key.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            .ToList();

        foreach (var key in keysToRemove)
        {
            memoryCache.Remove(key);
            _keyTracker.TryRemove(key, out _);
        }

        return ValueTask.CompletedTask;
    }

    public ValueTask<long> GetVersionAsync(string prefix, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(prefix);
        cancellationToken.ThrowIfCancellationRequested();

        var versionKey = $"{prefix}:version";
        var version = _versionTracker.GetOrAdd(versionKey, 1);
        return ValueTask.FromResult(version);
    }

    public ValueTask<long> InvalidateVersionAsync(string prefix, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(prefix);

        var versionKey = $"{prefix}:version";
        var newVersion = _versionTracker.AddOrUpdate(versionKey, 2, (key, oldValue) => oldValue + 1);

        return ValueTask.FromResult(newVersion);
    }

    public async ValueTask<string> BuildVersionedKeyAsync(
        string prefix,
        string key,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(prefix);
        ArgumentException.ThrowIfNullOrWhiteSpace(key);

        var version = await GetVersionAsync(prefix, cancellationToken);
        return $"{prefix}:{key}:v{version}";
    }
}
