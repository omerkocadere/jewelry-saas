namespace KuyumSmart.Application.Common.Interfaces;

public interface ICacheService
{
    ValueTask<T?> GetAsync<T>(string key, CancellationToken cancellationToken = default)
        where T : class;

    ValueTask<T> GetOrCreateAsync<T>(
        string key,
        Func<Task<T>> factory,
        TimeSpan? expiration = null,
        CancellationToken cancellationToken = default
    )
        where T : class;

    ValueTask SetAsync<T>(
        string key,
        T value,
        TimeSpan? expiration = null,
        CancellationToken cancellationToken = default
    )
        where T : class;

    ValueTask RemoveAsync(string key, CancellationToken cancellationToken = default);

    ValueTask<long> GetVersionAsync(string prefix, CancellationToken cancellationToken = default);

    ValueTask<long> InvalidateVersionAsync(string prefix, CancellationToken cancellationToken = default);

    ValueTask<string> BuildVersionedKeyAsync(string prefix, string key, CancellationToken cancellationToken = default);
}
