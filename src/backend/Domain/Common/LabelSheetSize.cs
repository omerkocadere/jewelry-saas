namespace KuyumSmart.Domain.Common;

/// <summary>
/// Standard paper sizes for printing items on a sheet.
/// When <c>null</c> (no size), individual thermal-printer pages are generated (one per product).
/// General-purpose — usable for labels, invoices, shipping documents, etc.
/// </summary>
public enum LabelSheetSize
{
    A4 = 1,
    A5,
    Letter,
}
