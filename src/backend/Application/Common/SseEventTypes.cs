namespace KuyumSmart.Application.Common;

/// <summary>
/// SSE event type name constants shared across all SSE endpoints and command handlers
/// (QR-scan live feed and per-user notifications).
/// These strings are sent to the frontend as the <c>event:</c> field in the SSE stream.
/// </summary>
public static class SseEventTypes
{
    /// <summary>Emitted once when the client first connects — carries the full current state (scan snapshot or recent notifications).</summary>
    public const string InitialState = "initial-state";

    /// <summary>Emitted when a product is scanned (success or duplicate).</summary>
    public const string ScanItem = "scan-item";

    /// <summary>Emitted when the scan session is closed or cancelled.</summary>
    public const string StatusChanged = "status-changed";

    /// <summary>Emitted when a new participant joins the scan session.</summary>
    public const string ParticipantJoined = "participant-joined";

    /// <summary>Emitted for each real-time per-user notification push.</summary>
    public const string Notification = "notification";

    /// <summary>A new order on the tenant's tracking panel — typed, or read in from the web shop.</summary>
    public const string OrderArrived = "order-arrived";

    /// <summary>Orders already on the tenant's tracking panel changed — the list is read again, with no ring.</summary>
    public const string OrderChanged = "order-changed";

    /// <summary>Keepalive heartbeat — sent every 30 s when no real event is pending. Clients should ignore it.</summary>
    public const string Ping = "ping";

    /// <summary>A price screen's board — everything the TV draws. Sent on connect and whenever it changes.</summary>
    public const string Board = "board";

    /// <summary>The screen was removed or its tenant paused; the TV goes back to its pairing code.</summary>
    public const string ScreenClosed = "screen-closed";
}
