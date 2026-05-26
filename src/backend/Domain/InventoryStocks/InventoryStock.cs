using KuyumSmart.Domain.Stores;

namespace KuyumSmart.Domain.InventoryStocks;

public class InventoryStock : BaseAuditableEntity<int>, ITenantEntity
{
    public int TenantId { get; set; }
    public int StoreId { get; set; }

    /// <summary>Store name captured at scan-open time. Historical reference — survives store rename/delete and removes the live JOIN to Stores.</summary>
    public string StoreName { get; set; } = string.Empty;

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
    public DateTime? ClosedAt { get; set; }

    /// <summary>True when the session was cancelled by the system (e.g. inactivity timeout) rather than a user.</summary>
    public bool AutoCanceled { get; set; }

    /// <summary>Why the session was cancelled; <c>null</c> when not cancelled.</summary>
    public CancelReason? CanceledReason { get; set; }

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

    /// <summary>
    /// Number of products whose lifecycle state changed between scan-open and scan-close
    /// (e.g. Active → Sold). Populated at finalize time.
    /// </summary>
    public int StateChangedCount { get; set; }

    /// <summary>Sum of gross weights of products counted in <see cref="StateChangedCount"/>.</summary>
    public decimal StateChangedGrossWeightTotal { get; set; }

    // Navigation properties
    public virtual Store? Store { get; set; }
    public virtual ICollection<InventoryStockDetail> Details { get; set; } = [];
    public virtual ICollection<InventoryStockProductSnapshot> ProductSnapshots { get; set; } = [];
    public virtual ICollection<InventoryStockParticipant> Participants { get; set; } = [];
}
