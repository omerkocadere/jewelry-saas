using KuyumSmart.Domain.Products;

namespace KuyumSmart.Domain.InventoryStocks;

public class InventoryStockDetail : BaseAuditableEntity<int>, ITenantEntity
{
    /// <summary>The tenant of the count it belongs to, held to it by the database.</summary>
    public int TenantId { get; set; }

    public int InventoryStockId { get; set; }

    /// <summary>
    /// Raw EPC (Electronic Product Code) read from the RFID tag.
    /// NULL for QR scan items — they have no physical RFID tag.
    /// The unique index on (InventoryStockId, Epc) filters out NULLs, so multiple
    /// QR items in the same session can coexist without violating the constraint.
    /// </summary>
    public string? Epc { get; set; }

    /// <summary>Resolved product ID. Always set — unresolvable RFID tags are discarded by the SP (INNER JOIN), QR scan validates before insert.</summary>
    public int ProductId { get; set; }

    // Navigation properties
    public virtual InventoryStock? InventoryStock { get; set; }
    public virtual Product? Product { get; set; }
}
