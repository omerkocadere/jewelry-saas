namespace KuyumSmart.Application.Common;

/// <summary>
/// Standard paper sizes for printing items on a sheet.
/// <see cref="None"/> means individual thermal-printer pages (one per product).
/// General-purpose — usable for labels, invoices, shipping documents, etc.
/// </summary>
public enum LabelSheetSize
{
    None = 0,
    A4,
    A5,
    Letter,
}
