using KuyumSmart.Application.Common.Interfaces.Services;

namespace KuyumSmart.Infrastructure.Services.ExchangeRates;

/// <summary>The feed's version, moved only by <see cref="RateFeedWatcher"/>.</summary>
/// <remarks>
/// A waiter holds the current signal; an advance completes it and hands out a fresh one. So a waiter who
/// asks <i>before</i> starting its work cannot miss a change that lands while it works.
/// </remarks>
internal sealed class RateFeed : IRateFeed
{
    private readonly Lock _gate = new();
    private long _version;
    private TaskCompletionSource _changed = NewSignal();

    public long Version => Interlocked.Read(ref _version);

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
