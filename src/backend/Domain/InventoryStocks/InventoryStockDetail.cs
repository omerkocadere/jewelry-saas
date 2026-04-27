using KuyumSmart.Domain.Products;

namespace KuyumSmart.Domain.InventoryStocks;

public class InventoryStockDetail : BaseEntity<int>, ITenantEntity
{
    public int TenantId { get; set; }

    public int InventoryStockId { get; set; }

    /// <summary>The raw EPC (Electronic Product Code) read from the RFID tag.</summary>
    public string Epc { get; set; } = string.Empty;

    /// <summary>Resolved product ID. NULL = tag could not be matched to any known product (drives <see cref="InventoryStock.UnknownTags"/>).</summary>
    public int? ProductId { get; set; }

    // Navigation properties
    public virtual InventoryStock? InventoryStock { get; set; }
    public virtual Product? Product { get; set; }
}
