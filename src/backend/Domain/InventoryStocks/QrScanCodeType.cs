namespace KuyumSmart.Domain.InventoryStocks;

/// <summary>
/// Discriminates how a product code was captured during a QR inventory scan session.
/// </summary>
public enum QrScanCodeType
{
    /// <summary>
    /// Code scanned by QR hardware (keyboard-wedge). The raw value is the ShortCode URL
    /// segment embedded in the label's QR code. Frontend strips the URL prefix and sends
    /// only the short-code token.
    /// </summary>
    ShortCode,

    /// <summary>
    /// Code entered manually using the physical label's plain product code (e.g. "ABC-001").
    /// Used when the QR scanner cannot read the label or the user opens the manual-entry dialog.
    /// </summary>
    ProductCode,
}
