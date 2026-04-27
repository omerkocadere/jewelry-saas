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
    /// </summary>
    public ProductState State { get; set; }

    public virtual InventoryStock? InventoryStock { get; set; }
}
