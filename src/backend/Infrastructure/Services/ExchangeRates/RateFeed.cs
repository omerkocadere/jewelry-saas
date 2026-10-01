using KuyumSmart.Application.Common.Interfaces.Services;

namespace KuyumSmart.Infrastructure.Services.ExchangeRates;

/// <summary>The feed's version, moved only by <see cref="RateFeedWatcher"/>, and how its reads are going.</summary>
/// <remarks>
/// A waiter holds the current signal; an advance completes it and hands out a fresh one. So a waiter who
/// asks <i>before</i> starting its work cannot miss a change that lands while it works.
/// </remarks>
internal sealed class RateFeed : IRateFeed
{
    private readonly Lock _gate = new();
    private long _version;
    private TaskCompletionSource _changed = NewSignal();

    // UTC ticks; 0 is "never" and "not failing".
    private long _lastReadTicks;
    private long _failingSinceTicks;

    public long Version => Interlocked.Read(ref _version);

    /// <summary>When the watcher last read the table, or null before its first read.</summary>
    public DateTimeOffset? LastReadAt => FromTicks(Interlocked.Read(ref _lastReadTicks));

    /// <summary>When the watcher's reads began failing, or null while they succeed.</summary>
    public DateTimeOffset? FailingSince => FromTicks(Interlocked.Read(ref _failingSinceTicks));

    /// <summary>A read landed: the feed is being watched again, if it had stopped being.</summary>
    internal void Read(DateTimeOffset at)
    {
        Interlocked.Exchange(ref _lastReadTicks, at.UtcTicks);
        Interlocked.Exchange(ref _failingSinceTicks, 0);
    }

    /// <summary>A read failed. The first failure of a run is the one kept.</summary>
    internal void Failed(DateTimeOffset at) => Interlocked.CompareExchange(ref _failingSinceTicks, at.UtcTicks, 0);

    private static DateTimeOffset? FromTicks(long ticks) =>
        ticks == 0 ? null : new DateTimeOffset(ticks, TimeSpan.Zero);

    public Task ChangedAsync(CancellationToken cancellationToken)
    {
        Task changed;
        lock (_gate)
            changed = _changed.Task;

        return changed.WaitAsync(cancellationToken);
    }

    /// <returns>Whether the version moved — only a larger id moves it.</returns>
    public bool Advance(long newestId)
    {
        TaskCompletionSource released;

        lock (_gate)
        {
            if (newestId <= _version)
                return false;

            Interlocked.Exchange(ref _version, newestId);
            released = _changed;
            _changed = NewSignal();
        }

        released.TrySetResult();
        return true;
    }

    private static TaskCompletionSource NewSignal() => new(TaskCreationOptions.RunContinuationsAsynchronously);
}
