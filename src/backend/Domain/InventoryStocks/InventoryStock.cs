using KuyumSmart.Domain.Stores;

namespace KuyumSmart.Domain.InventoryStocks;

public class InventoryStock : BaseAuditableEntity<int>, ITenantEntity
{
    public int TenantId { get; set; }
    public int StoreId { get; set; }

    /// <summary>Store name captured at scan-open time. Historical reference — survives store rename/delete and removes the live JOIN to Stores.</summary>
    public string StoreName { get; set; } = string.Empty;

    public string? Notes { get; set; }

    // Snapshot counts — StockAtCount/FoundCount/MissingCount/SurplusCount are populated
    // by the RFID SPs (open + close); TagsScanned/UnknownTags by the completion SP only.
    public int StockAtCount { get; set; }
    public int FoundCount { get; set; }
    public int MissingCount { get; set; }
    public int SurplusCount { get; set; }

    /// <summary>Distinct RFID tags resolved to a known product at scan-close time.</summary>
    public int TagsScanned { get; set; }

    /// <summary>RFID tags scanned but not resolvable to any known product at scan-close time.</summary>
    public int UnknownTags { get; set; }

    // Navigation properties
    public virtual Store? Store { get; set; }
    public virtual ICollection<InventoryStockDetail> Details { get; set; } = [];
    public virtual ICollection<InventoryStockProductSnapshot> ProductSnapshots { get; set; } = [];
}
