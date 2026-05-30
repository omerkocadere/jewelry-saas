namespace KuyumSmart.Domain.InventoryStocks;

/// <summary>
/// Why an inventory scan session was cancelled.
/// </summary>
public enum CancelReason
{
    /// <summary>An owner or admin explicitly cancelled the session.</summary>
    ManualUserAction = 1,

    /// <summary>The session was cancelled automatically after exceeding the inactivity timeout.</summary>
    Timeout = 2,
}
