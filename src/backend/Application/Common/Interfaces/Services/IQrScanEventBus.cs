using System.Threading.Channels;

namespace KuyumSmart.Application.Common.Interfaces.Services;

/// <summary>
/// Payload for a single SSE event pushed to connected QR-scan clients.
/// </summary>
/// <param name="EventType">SSE event name (e.g. "scan-item", "status-changed").</param>
/// <param name="Data">JSON-serialised event payload string.</param>
public sealed record QrScanBusEvent(string EventType, string Data);

/// <summary>
/// In-process pub/sub bus that delivers real-time scan events to SSE-connected clients.
/// One channel per connected client; keyed by inventory-stock (scan session) ID.
///
/// Lifetime: Singleton — lives for the duration of the application.
/// </summary>
public interface IQrScanEventBus
{
    /// <summary>Registers a new SSE subscriber for the given scan session.</summary>
    ChannelReader<QrScanBusEvent> Subscribe(int scanId);

    /// <summary>Removes a subscriber (called when the SSE connection closes).</summary>
    void Unsubscribe(int scanId, ChannelReader<QrScanBusEvent> reader);

    /// <summary>Publishes an event to all active subscribers for the scan session.</summary>
    void Publish(int scanId, QrScanBusEvent @event);

    /// <summary>
    /// Completes all subscriber channels for the scan session.
    /// Call this after publishing a terminal event (Closed / Canceled) so that
    /// SSE streams terminate cleanly instead of waiting for client disconnection.
    /// </summary>
    void Close(int scanId);
}
