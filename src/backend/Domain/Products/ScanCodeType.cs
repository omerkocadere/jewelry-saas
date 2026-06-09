namespace KuyumSmart.Domain.Products;

/// <summary>
/// Discriminates how a product code was supplied to the scan endpoint.
/// Mirrors the pattern of <see cref="KuyumSmart.Domain.InventoryStocks.QrScanCodeType"/>.
/// </summary>
public enum ScanCodeType
{
    /// <summary>
    /// Automatic detection (default): Sqids round-trip validation decides the path.
    /// Passes → ShortCode cross-tenant lookup by decoded product ID.
    /// Fails → tenant-scoped lookup by CustomBarcode or product Code.
    /// </summary>
    Auto,

    /// <summary>
    /// Caller guarantees the value is a plain product Code (e.g. "ABC-001").
    /// Bypasses Sqids detection and CustomBarcode matching; does a direct Code-only lookup.
    /// </summary>
    ProductCode,
}
