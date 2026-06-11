using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Threading.Channels;

namespace KuyumSmart.Infrastructure.Services;

/// <summary>
/// Generic in-process fan-out pub/sub over channels. Singleton lifetime.
///
/// Holds one channel per connected SSE client, grouped by an int key (scan-session ID,
/// user ID, …). Uses ConcurrentDictionary + ImmutableArray so Publish() is fully lock-free:
/// it reads the current immutable snapshot via a single volatile read and iterates without
/// holding any lock. Subscribe/Unsubscribe use ConcurrentDictionary's built-in CAS loop to
/// atomically swap in a new ImmutableArray, so multiple SSE clients can watch the same key
/// simultaneously (e.g. tablet + desktop tab open at once).
///
/// WHY ConcurrentDictionary (not a single channel):
///   The bus is a singleton shared across ALL tenants. Each tenant has its own key, so the
///   dictionary holds many concurrent groups (one per active scan / user). The
///   ImmutableArray&lt;Channel&gt; per key allows multiple subscribers within one group.
///
/// Close vs Unsubscribe:
///   Unsubscribe(key, reader) — removes a single SSE client from the array.
///     Called when: a browser tab closes or the connection drops.
///     Effect: only that reader is removed; other clients keep receiving events.
///
///   Close(key) — removes the entire entry and calls TryComplete() on every channel.
///     Called when: the group's lifetime ends (e.g. a scan session completes or is cancelled).
///     Effect: all ChannelReader await-foreach loops terminate — without TryComplete() the SSE
///     endpoint would never close and the request would leak until the process restarts.
///
/// Subclasses supply the backing channel via <see cref="CreateChannel"/>, choosing the overflow
/// policy (e.g. bounded DropOldest vs unbounded) appropriate to their event stream.
/// </summary>
public abstract class ChannelFanOutBus<TEvent>
{
    private readonly ConcurrentDictionary<int, ImmutableArray<Channel<TEvent>>> _channels = new();

    /// <summary>Creates the backing channel for a new subscriber. Subclasses pick the overflow policy.</summary>
    protected abstract Channel<TEvent> CreateChannel();

    public ChannelReader<TEvent> Subscribe(int key)
    {
        var channel = CreateChannel();

        _channels.AddOrUpdate(
            key,
            addValueFactory: _ => [channel],
            updateValueFactory: (_, existing) => existing.Add(channel)
        );

        return channel.Reader;
    }

    public void Unsubscribe(int key, ChannelReader<TEvent> reader)
    {
        _channels.AddOrUpdate(
            key,
            addValueFactory: _ => [],
            updateValueFactory: (_, existing) => existing.RemoveAll(c => ReferenceEquals(c.Reader, reader))
        );
    }

    public void Publish(int key, TEvent @event)
    {
        if (!_channels.TryGetValue(key, out var channels))
            return;

        foreach (var channel in channels)
            channel.Writer.TryWrite(@event);
    }

    public void Close(int key)
    {
        if (!_channels.TryRemove(key, out var channels))
            return;

        foreach (var channel in channels)
            channel.Writer.TryComplete();
    }
}
