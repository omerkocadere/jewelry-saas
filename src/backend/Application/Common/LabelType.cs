namespace KuyumSmart.Application.Common;

/// <summary>
/// Physical label format for jewelry hang-tags.
/// </summary>
public enum LabelType
{
    /// <summary>
    /// Bone (dumbbell) label: [Face₁ 30mm | Neck 10mm | Face₂ 30mm] = 70 × 10 mm.
    /// The neck wraps around the jewelry wire; both faces fold outward.
    /// </summary>
    Bone,

    /// <summary>
    /// Flag (bookmark) label: [Content 42mm | Tail 30mm] = 72 × 10 mm.
    /// The tail wraps around the wire; the content face faces outward.
    /// </summary>
    Flag,
}
