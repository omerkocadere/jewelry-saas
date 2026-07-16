using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Stores;

namespace KuyumSmart.Domain.InventoryStocks;

public class InventoryStock : BaseAuditableEntity<int>, ITenantEntity
{
    public int TenantId { get; set; }
    public int StoreId { get; set; }

    /// <summary>Store name captured at scan-open time. Historical reference — survives store rename/delete and removes the live JOIN to Stores.</summary>
    public string StoreName { get; set; } = string.Empty;

    /// <summary>
    /// Scan scope. <c>null</c> means the whole store was counted; a value means only this category
    /// was counted (QR scans only — the user may narrow a QR scan to a single category). Always
    /// <c>null</c> for RFID, which always scans the whole store.
    /// </summary>
    public int? CategoryId { get; set; }

    /// <summary>
    /// Category name frozen at scan-open time (display/audit) — survives category rename/delete,
    /// mirroring <see cref="StoreName"/>. <c>null</c> when the whole store was counted.
    /// </summary>
    public string? CategoryName { get; set; }

    /// <summary>
    /// Karat (ayar) scope. <c>null</c> means all karats were counted; a value means only that gold
    /// karat's active products. Independent of <see cref="CategoryId"/> (both may be set —
    /// intersection). No frozen display string: <see cref="Karat"/> is a static enum the client
    /// renders itself.
    /// </summary>
    public Karat? Purity { get; set; }

    public string? Notes { get; set; }

    /// <summary>How the scan is performed (RFID single-shot vs. QR multi-participant session).</summary>
    public InventoryScanType ScanType { get; set; }

    /// <summary>
    /// Lifecycle status of the scan session.
    /// RFID: always <c>Closed</c> — set by the completion SP when the scan is finalized.
    /// QR: <c>Open</c> while in progress, <c>Closed</c> after finalization, <c>Canceled</c> if abandoned.
    /// </summary>
    public InventoryStockStatus? Status { get; set; }

    /// <summary>Timestamp at which a QR session moved out of <see cref="InventoryStockStatus.Open"/>.</summary>
    public DateTimeOffset? ClosedAt { get; set; }

    /// <summary>True when the session was cancelled by the system (e.g. inactivity timeout) rather than a user.</summary>
    public bool AutoCanceled { get; set; }

    /// <summary>Why the session was cancelled; <c>null</c> when not cancelled.</summary>
    public CancelReason? CanceledReason { get; set; }

    // Snapshot counts — StockAtCount/FoundCount/MissingCount/SurplusCount are populated
    // by the RFID SPs (open + close); TagsScanned by the completion SP only.
    public int StockAtCount { get; set; }
    public int FoundCount { get; set; }
    public int MissingCount { get; set; }
    public int SurplusCount { get; set; }

    /// <summary>Total InventoryStockDetails rows for the scan. For RFID: always resolved (INNER JOIN discards unresolvable EPCs). For QR: always set at item-register time.</summary>
    public int TagsScanned { get; set; }

    /// <summary>
    /// Number of products whose lifecycle state changed between scan-open and scan-close
    /// (e.g. Active → Sold). Populated at finalize time.
    /// </summary>
    public int StateChangedCount { get; set; }

    /// <summary>Sum of gross weights of products counted in <see cref="StateChangedCount"/>.</summary>
    public decimal StateChangedGrossWeightTotal { get; set; }

    /// <summary>Sum of gross weights of all Stock-kind snapshots (Kind = 1). Computed at finalize time.</summary>
    public decimal StockGrossWeightTotal { get; set; }

    /// <summary>Sum of gross weights of Found products (active Stock-kind snapshots that were scanned). Computed at finalize time.</summary>
    public decimal FoundGrossWeightTotal { get; set; }

    /// <summary>Sum of gross weights of Missing products (active Stock-kind snapshots that were NOT scanned). Computed at finalize time.</summary>
    public decimal MissingGrossWeightTotal { get; set; }

    /// <summary>Sum of gross weights of Surplus snapshots (Kind = 2). Computed at finalize time.</summary>
    public decimal SurplusGrossWeightTotal { get; set; }

    // Navigation properties
    public virtual Store? Store { get; set; }
    public virtual ICollection<InventoryStockDetail> Details { get; set; } = [];
    public virtual ICollection<InventoryStockProductSnapshot> ProductSnapshots { get; set; } = [];
    public virtual ICollection<InventoryStockParticipant> Participants { get; set; } = [];
}
