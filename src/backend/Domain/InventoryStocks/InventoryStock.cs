using KuyumSmart.Domain.Stores;
using KuyumSmart.Domain.Tenants;

namespace KuyumSmart.Domain.InventoryStocks;

public class InventoryStock : BaseEntity<int>, ITenantEntity
{
    public int TenantId { get; set; }
    public int StoreId { get; set; }
    public string? Notes { get; set; }
    public DateTimeOffset Created { get; set; }

    // Snapshot counts — populated by RFID_InsInventoryStock SP at scan time.
    // Null for records created before this feature was introduced.
    public int? TotalActiveInStore { get; set; }
    public int? FoundCount { get; set; }
    public int? MissingCount { get; set; }
    public int? UnknownCount { get; set; }

    // Navigation properties
    public virtual Tenant? Tenant { get; set; }
    public virtual Store? Store { get; set; }
    public virtual ICollection<InventoryStockDetail> Details { get; set; } = [];
    public virtual ICollection<InventoryStockProductSnapshot> ProductSnapshots { get; set; } = [];
}
