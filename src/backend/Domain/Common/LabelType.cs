namespace KuyumSmart.Domain.Common;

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
    /// RFID label: [Upper (QR+StoreName) / Lower (Code+optional purity/weight) | Tail] = 65 × 28 mm.
    /// Two stacked zones on the face, each 25 mm wide × 14 mm tall; the tail houses the RFID chip (no-print zone).
    /// </summary>
    Rfid,
}
