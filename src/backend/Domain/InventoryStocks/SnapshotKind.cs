namespace KuyumSmart.Domain.InventoryStocks;

/// <summary>
/// Marks the origin of an <see cref="InventoryStockProductSnapshot"/> row.
/// All product views (Found / Missing / Surplus) on the report screen are
/// served from the snapshot table by filtering on this column.
/// </summary>
public enum SnapshotKind
{
    /// <summary>
    /// Captured at scan-open time by <c>RFID_GetProductSnapshot</c>:
    /// every active product belonging to the scanned store.
    /// Found = Stock ∩ scanned tags. Missing = Stock − scanned tags.
    /// </summary>
    Stock = 1,

    /// <summary>
    /// Captured at scan-close time by <c>RFID_InsInventoryStock</c>:
    /// resolved tags whose product is not in the Stock snapshot
    /// (sold, archived, or belonging to another store).
    /// </summary>
    Surplus = 2,
}
