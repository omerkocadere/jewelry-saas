namespace KuyumSmart.Domain.InventoryStocks;

/// <summary>
/// How an inventory scan session is performed. Determines the workflow
/// (single-shot RFID sweep vs. interactive multi-participant QR scanning).
/// </summary>
public enum InventoryScanType
{
    /// <summary>RFID handheld sweep — opened, scanned, and closed in one operation.</summary>
    Rfid = 1,

    /// <summary>QR / short-code scanning — long-lived session with participants, open/close lifecycle.</summary>
    QrCode = 2,
}
