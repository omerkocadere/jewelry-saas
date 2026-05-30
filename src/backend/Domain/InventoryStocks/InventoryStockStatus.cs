namespace KuyumSmart.Domain.InventoryStocks;

/// <summary>
/// Lifecycle status of an inventory scan session.
/// Both RFID and QR scans use this enum; RFID scans are set to <c>Closed</c> by the completion SP.
/// </summary>
public enum InventoryStockStatus
{
    /// <summary>Session is in progress; participants can scan products.</summary>
    Open = 1,

    /// <summary>Session was finalized; report is immutable. Used by both QR (explicit finalize) and RFID (set by SP at close).</summary>
    Closed = 2,

    /// <summary>Session was cancelled before finalization; no report produced. QR only.</summary>
    Canceled = 3,
}
