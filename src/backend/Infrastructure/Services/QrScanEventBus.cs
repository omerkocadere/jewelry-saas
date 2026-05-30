using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Threading.Channels;

namespace KuyumSmart.Infrastructure.Services;

/// <summary>
/// In-process pub/sub bus for QR-scan SSE events. Singleton lifetime.
///
/// Design: one bounded channel per connected SSE client, keyed by scan-session ID.
/// Uses ConcurrentDictionary + ImmutableArray so Publish() is fully lock-free —
/// it reads the current immutable snapshot via a single volatile read and iterates
/// without holding any lock. Subscribe/Unsubscribe use ConcurrentDictionary's
/// built-in CAS loop to atomically swap in a new ImmutableArray. Channels use
/// DropOldest overflow strategy so a lagging subscriber degrades gracefully.
///
/// WHY ConcurrentDictionary (not a single channel):
///   This service is a singleton shared across ALL tenants. Each tenant has its own
///   scanId, so the dictionary holds many concurrent scans (one per active tenant).
///   The ImmutableArray<Channel> per key allows multiple SSE clients to watch the
///   same scan simultaneously (e.g. tablet + desktop tab open at the same time).
///
/// Close vs Unsubscribe:
///   Unsubscribe(scanId, reader) — removes a single SSE client from the array.
///     Called when: a browser tab closes or the connection drops.
///     Effect: only that reader is removed; other clients keep receiving events.
///
///   Close(scanId) — removes the entire entry and calls TryComplete() on every channel.
///     Called when: the scan session ends (completed or cancelled).
///     Effect: all ChannelReader.await-foreach loops terminate — without TryComplete()
///     the SSE endpoint would never close and the request would leak until the process restarts.
/// </summary>
public sealed class QrScanEventBus : IQrScanEventBus
{
    private readonly ConcurrentDictionary<int, ImmutableArray<Channel<QrScanBusEvent>>> _channels = new();

    public ChannelReader<QrScanBusEvent> Subscribe(int scanId)
    {
        var channel = Channel.CreateBounded<QrScanBusEvent>(
            new BoundedChannelOptions(100)
            {
                SingleWriter = false,
                SingleReader = true,
                FullMode = BoundedChannelFullMode.DropOldest,
            }
        );

        _channels.AddOrUpdate(
            scanId,
            addValueFactory: _ => [channel],
            updateValueFactory: (_, existing) => existing.Add(channel)
        );

        return channel.Reader;
    }

    public void Unsubscribe(int scanId, ChannelReader<QrScanBusEvent> reader)
    {
        _channels.AddOrUpdate(
            scanId,
            addValueFactory: _ => [],
            updateValueFactory: (_, existing) => existing.RemoveAll(c => ReferenceEquals(c.Reader, reader))
        );
    }

    public void Publish(int scanId, QrScanBusEvent @event)
    {
        if (!_channels.TryGetValue(scanId, out var channels))
            return;

        foreach (var channel in channels)
            channel.Writer.TryWrite(@event);
    }

    public void Close(int scanId)
    {
        if (!_channels.TryRemove(scanId, out var channels))
            return;

        foreach (var channel in channels)
            channel.Writer.TryComplete();
    }
}
