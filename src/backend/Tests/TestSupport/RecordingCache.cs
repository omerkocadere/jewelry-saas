using KuyumSmart.Application.Common.Interfaces;

namespace KuyumSmart.Tests.TestSupport;

/// <summary>
/// A cache that remembers by key, forgets by tag, and records what it was asked — enough to prove a
/// caller keys, tags and expires what it caches the way it means to, without a HybridCache.
/// </summary>
internal sealed class RecordingCache : ICacheService
{
    private readonly Dictionary<string, (object? Value, IReadOnlyCollection<string> Tags)> _entries = new(
        StringComparer.Ordinal
    );

    public List<(string Key, IReadOnlyCollection<string> Tags, TimeSpan? Expiration)> Writes { get; } = [];

    /// <summary>Every tag the caller asked to forget, in order, whether anything carried it or not.</summary>
    public List<string> RemovedTags { get; } = [];

    public async ValueTask<T> GetOrCreateAsync<T>(
        string key,
        Func<CancellationToken, ValueTask<T>> factory,
        IReadOnlyCollection<string>? tags = null,
        TimeSpan? expiration = null,
        CancellationToken cancellationToken = default
    )
    {
        if (_entries.TryGetValue(key, out var hit))
            return (T)hit.Value!;

        var value = await factory(cancellationToken);
        _entries[key] = (value, tags ?? []);
        Writes.Add((key, tags ?? [], expiration));
        return value;
    }

    public ValueTask RemoveAsync(string key, CancellationToken cancellationToken = default)
    {
        _entries.Remove(key);
        return ValueTask.CompletedTask;
    }

    public ValueTask RemoveByTagAsync(string tag, CancellationToken cancellationToken = default)
    {
        RemovedTags.Add(tag);
        foreach (var key in _entries.Where(entry => entry.Value.Tags.Contains(tag)).Select(entry => entry.Key).ToList())
            _entries.Remove(key);

        return ValueTask.CompletedTask;
    }
}
