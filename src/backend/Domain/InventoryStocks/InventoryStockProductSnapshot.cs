using KuyumSmart.Domain.Products;

namespace KuyumSmart.Domain.InventoryStocks;

/// <summary>
/// Single source of truth for the inventory scan product report.
/// Two row kinds — distinguished by <see cref="Kind"/> — are populated at different stages:
/// <list type="bullet">
///   <item><description><c>Stock</c> rows: every active product of the scanned store, captured at scan-open by <c>RFID_GetProductSnapshot</c>. Drives Found / Missing buckets.</description></item>
///   <item><description><c>Surplus</c> rows: resolved tags whose product is not in the Stock snapshot, captured at scan-close by <c>RFID_InsInventoryStock</c> with the product's live store + state. Drives the Surplus bucket.</description></item>
/// </list>
/// Rows are immutable after their respective SP writes them.
/// </summary>
public class InventoryStockProductSnapshot : ITenantEntity
{
    /// <summary>The tenant of the count it belongs to, held to it by the database.</summary>
    public int TenantId { get; set; }

    public int InventoryStockId { get; set; }
    public int ProductId { get; set; }

    /// <summary>
    /// For <c>Stock</c> rows: the store this scan covers (always equals the parent <see cref="InventoryStock.StoreId"/>).
    /// For <c>Surplus</c> rows: the product's <em>current</em> store at scan-close time.
    /// </summary>
    public int StoreId { get; set; }

    /// <summary>Denormalized store name matching <see cref="StoreId"/>. Survives later store renames.</summary>
    public string StoreName { get; set; } = string.Empty;

    public SnapshotKind Kind { get; set; }

    // Product details captured at snapshot-write time.
    // Names are denormalized for display; IDs anchor the record to the original entity.
    public string Code { get; set; } = string.Empty;
    public string? CustomBarcode { get; set; }
    public string? ShortCode { get; set; }
    public int CategoryId { get; set; }
    public string CategoryName { get; set; } = string.Empty;
    public MetalType MetalType { get; set; }
    public Karat Purity { get; set; }
    public decimal? GrossWeight { get; set; }
    public decimal? NetWeight { get; set; }

    /// <summary>
    /// Product lifecycle state captured at snapshot-write time.
    /// For <c>Stock</c> rows this is always <see cref="ProductState.Active"/> (the SP filters on it);
    /// for <c>Surplus</c> rows this is the product's live state — typically <see cref="ProductState.Sold"/>
    /// or <see cref="ProductState.Archived"/>, occasionally <see cref="ProductState.Active"/> when the
    /// product belongs to a different store.
    /// <para>
    /// <b>Known race condition:</b> a <c>Surplus</c> row with <c>State = Active</c> and the same
    /// <c>StoreId</c> as the scan session does not necessarily indicate a data error. It can occur
    /// when the product was moved into (or activated in) the scanned store <em>after</em>
    /// <c>RFID_GetProductSnapshot</c> ran but <em>before</em> <c>RFID_InsInventoryStock</c> closed
    /// the session. The scan window is typically short, so the probability is low and the impact
    /// is accepted as a known trade-off. See <c>docs/INVENTORY-SCAN.md</c>.
    /// </para>
    /// </summary>
    public ProductState State { get; set; }

    /// <summary>
    /// For <c>Stock</c> rows (QR scans only): the product's lifecycle state at scan-close time.
    /// Populated by the finalize logic when it differs from <see cref="State"/> captured at open,
    /// signalling that the product transitioned (e.g. Active → Sold) during the scan window.
    /// Always <c>null</c> for RFID rows and for <c>Surplus</c> rows.
    /// </summary>
    public ProductState? StateAtClose { get; set; }

    /// <summary>
    /// ImageKey of the product's first display image at snapshot-write time.
    /// Populated by all four insertion paths so the report can show thumbnails without
    /// joining back to <c>ProductImages</c> on every page fetch.
    /// Null for historical rows created before this column was added.
    /// </summary>
    public string? ImageKey { get; set; }

    public virtual InventoryStock? InventoryStock { get; set; }
}
