namespace KuyumSmart.Application.Common;

/// <summary>
/// Physical label format for jewelry hang-tags.
/// </summary>
public enum LabelType
{
    /// <summary>
    /// Flag (bookmark) label: [Face₁ (QR+StoreName) 27mm | Face₂ weight+code 27mm | Neck 40mm] = 94 × 14 mm.
    /// The neck wraps around the wire; the content face faces outward.
    /// </summary>
    Flag,

    /// <summary>
    /// RFID label: [Upper (QR+StoreName) / Lower (Code+optional purity/weight) | Tail] = 68 × 28 mm.
    /// Two stacked 28 × 14 mm zones on the face; the tail houses the RFID chip (no-print zone).
    /// </summary>
    Rfid,
}
