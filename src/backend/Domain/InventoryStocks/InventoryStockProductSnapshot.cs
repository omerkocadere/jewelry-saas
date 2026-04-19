using KuyumSmart.Domain.Products;

namespace KuyumSmart.Domain.InventoryStocks;

/// <summary>
/// Snapshot of products that were active in the store at the time of the RFID scan.
/// Populated by RFID_InsInventoryStock SP — never modified after creation.
/// Enables historically-accurate reports even after products are sold, deleted, or modified.
/// </summary>
public class InventoryStockProductSnapshot
{
    public int InventoryStockId { get; set; }
    public int ProductId { get; set; }

    // Product details captured at scan time
    public string Code { get; set; } = string.Empty;
    public string? CustomBarcode { get; set; }
    public string? ShortCode { get; set; }
    public string CategoryName { get; set; } = string.Empty;
    public MetalType MetalType { get; set; }
    public Karat Purity { get; set; }
    public decimal? GrossWeight { get; set; }
    public decimal? NetWeight { get; set; }

    public virtual InventoryStock? InventoryStock { get; set; }
}
