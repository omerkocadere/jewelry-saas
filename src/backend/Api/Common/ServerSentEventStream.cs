using System.Diagnostics;
using System.Net.ServerSentEvents;
using System.Runtime.CompilerServices;
using System.Threading.Channels;
using KuyumSmart.Application.Common;

namespace KuyumSmart.Api.Common;

/// <summary>
/// The Server-Sent Events pump shared by every SSE endpoint that streams an event bus.
///
/// Each of those endpoints follows the same shape: subscribe to an in-process event bus, send one
/// <c>initial-state</c> event, then stream live events forever with a 30-second <c>ping</c>
/// keepalive, releasing the subscription when the client disconnects. This helper owns that
/// loop so the endpoints differ only in <i>what</i> they stream, never in <i>how</i>. The price
/// boards have no bus — they ask again on every tick — so they run their own loop
/// (<see cref="PriceScreenStream"/>) and share only <see cref="KeepAliveInterval"/>.
///
/// The caller is responsible for the pre-stream work that can still produce an HTTP status:
/// subscribe first (to avoid missing an event published between subscribe and the state query),
/// await the initial-state query, and on failure unsubscribe and return a problem result —
/// once this pump starts yielding, the response status is already committed.
/// </summary>
internal static partial class ServerSentEventStream
{
    /// <summary>
    /// Keepalive heartbeat interval — emitted when no real event is pending to defeat proxy idle timeouts. Every
    /// SSE stream's, the price boards' too.
    /// </summary>
    internal static readonly TimeSpan KeepAliveInterval = TimeSpan.FromSeconds(30);

    /// <summary>
    /// Streams <paramref name="initialEvent"/> followed by every event drained from
    /// <paramref name="reader"/>, interleaving <c>ping</c> keepalives during idle periods and
    /// invoking <paramref name="onDisconnect"/> exactly once when the stream ends for any reason.
    /// </summary>
    /// <param name="initialEvent">The already-serialized <c>initial-state</c> event sent first.</param>
    /// <param name="reader">The subscriber channel to drain live events from.</param>
    /// <param name="map">Projects a bus event onto the wire — serializes the payload and picks the event type.</param>
    /// <param name="onDisconnect">Cleanup run in <c>finally</c> (typically <c>() =&gt; bus.Unsubscribe(key, reader)</c>).</param>
    /// <param name="logger">Logger for the open/close lifetime trace; identity (UserId/TenantId) is added by the ambient Serilog log context.</param>
    /// <param name="streamName">Short label identifying which SSE endpoint this is (e.g. <c>notifications</c>, <c>qr-scan</c>), so the two streams are distinguishable in logs.</param>
    /// <param name="ct">
    /// Request-aborted token — linked to the server stopping by <c>StreamShutdownMiddleware</c>; cancellation ends
    /// the stream and runs <paramref name="onDisconnect"/>.
    /// </param>
    public static async IAsyncEnumerable<SseItem<string>> Stream<T>(
        SseItem<string> initialEvent,
        ChannelReader<T> reader,
        Func<T, SseItem<string>> map,
        Action onDisconnect,
        ILogger logger,
        string streamName,
        [EnumeratorCancellation] CancellationToken ct
    )
    {
        // Monotonic stopwatch (not wall-clock / TimeProvider) so the logged lifetime is accurate and
        // immune to clock adjustments. A plain Stopwatch timestamp keeps this infra-level pump free of
        // DI for what is purely a diagnostic concern.
        var startTimestamp = Stopwatch.GetTimestamp();
        LogConnectionOpened(logger, streamName);
        try
        {
            // initial-state is yielded INSIDE the try so onDisconnect always runs — even if the
            // client disconnects while suspended on this very first event.
            yield return initialEvent;

            while (true)
            {
                // null  → 30 s idle timeout, send ping
                // false → channel completed or client disconnected
                // true  → items available, drain the buffer
                var canRead = await WaitToReadOrPingAsync(reader, ct);

                if (canRead is null)
                {
                    yield return new SseItem<string>(string.Empty, eventType: SseEventTypes.Ping);
                    continue;
                }

                if (!canRead.Value)
                    break;

                while (reader.TryRead(out var evt))
                    yield return map(evt);
            }
        }
        finally
        {
            onDisconnect();
            // Logged at Debug on purpose: a closing SSE connection that lived for hours is normal, not
            // noteworthy. The honest lifetime here replaces the misleading multi-hour "response time"
            // that Serilog's (now Debug-demoted) request-completion line reported for this same request.
            // Raise the Debug threshold when diagnosing reconnect storms (many short-lived opens/closes)
            // or subscription leaks (opens without matching closes).
            LogConnectionClosed(logger, streamName, Stopwatch.GetElapsedTime(startTimestamp).TotalSeconds);
        }
    }

    /// <summary>
    /// Two buses on one stream: each drained as it fills and projected onto the wire, into the one reader
    /// <see cref="Stream{T}"/> takes (with an identity <c>map</c>). The notification stream carries a tenant's new and
    /// changed orders this way, so a tab holds one long-lived request, not several — over HTTP/1.1 a browser allows six
    /// per host across all its tabs. The merged reader completes once both sources have; the request ending stops both.
    /// It holds one item and makes the drains wait, so a slow client backs up into each bus's own channel, where that
    /// bus's overflow rule applies: the new orders' bus drops its oldest, and the change bus lets the tab go.
    /// </summary>
    public static ChannelReader<SseItem<string>> Merge<TFirst, TSecond>(
        ChannelReader<TFirst> first,
        Func<TFirst, SseItem<string>> mapFirst,
        ChannelReader<TSecond> second,
        Func<TSecond, SseItem<string>> mapSecond,
        CancellationToken ct
    )
    {
        var merged = Channel.CreateBounded<SseItem<string>>(
            new BoundedChannelOptions(1) { SingleReader = true, FullMode = BoundedChannelFullMode.Wait }
        );

        async Task CompleteWhenDrained()
        {
            try
            {
                await Task.WhenAll(
                    Drain(first, mapFirst, merged.Writer, ct),
                    Drain(second, mapSecond, merged.Writer, ct)
                );
                merged.Writer.TryComplete();
            }
            catch (Exception ex)
            {
                // Handed to the reader, so the stream's own request fails with it and is logged — never a stream that
                // ends with no word of why.
                merged.Writer.TryComplete(ex);
            }
        }

        _ = CompleteWhenDrained();
        return merged.Reader;
    }

    private static async Task Drain<T>(
        ChannelReader<T> reader,
        Func<T, SseItem<string>> map,
        ChannelWriter<SseItem<string>> writer,
        CancellationToken ct
    )
    {
        try
        {
            await foreach (var item in reader.ReadAllAsync(ct))
                await writer.WriteAsync(map(item), ct);
        }
        catch (OperationCanceledException)
        {
            // The client went away: the stream's own loop runs the unsubscribe.
        }
    }

    /// <summary>
    /// Waits for the channel to have data, with a 30-second keepalive timeout.
    /// Returns <see langword="true"/> when items are available,
    /// <see langword="false"/> when the channel is complete or the client disconnected, and
    /// <see langword="null"/> when the 30-second timeout fires (caller should send a ping).
    /// </summary>
    private static async Task<bool?> WaitToReadOrPingAsync<T>(ChannelReader<T> reader, CancellationToken ct)
    {
        using var pingCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        pingCts.CancelAfter(KeepAliveInterval);
        try
        {
            return await reader.WaitToReadAsync(pingCts.Token);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            return false; // client disconnected — signal graceful shutdown, no error
        }
        catch (OperationCanceledException)
        {
            return null; // keepalive timer fired — send ping
        }
    }

    [LoggerMessage(LogLevel.Debug, "SSE connection opened: {StreamName}")]
    private static partial void LogConnectionOpened(ILogger logger, string streamName);

    [LoggerMessage(LogLevel.Debug, "SSE connection closed: {StreamName} (lasted {DurationSeconds:0.0} s)")]
    private static partial void LogConnectionClosed(ILogger logger, string streamName, double durationSeconds);
}
