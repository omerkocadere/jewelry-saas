using KuyumSmart.Domain.InventoryStocks;

namespace KuyumSmart.Application.InventoryStocks.Common;

public record InventoryStockSummaryDto
{
    public int Id { get; init; }
    public int StoreId { get; init; }
    public string StoreName { get; init; } = string.Empty;
    public string? Notes { get; init; }
    public DateTimeOffset Created { get; init; }

    /// <summary>Id of the user who opened the scan session. Used internally during enrichment
    /// to derive <see cref="CreatedByUserName"/> from the participants list.</summary>
    public int? CreatedBy { get; init; }

    /// <summary>Display name of the user who started the scan (RFID creator or QR session opener). Falls back through "First Last" → UserName → Email.</summary>
    public string CreatedByUserName { get; set; } = string.Empty;

    public int StockAtCount { get; init; }
    public int FoundCount { get; init; }
    public int MissingCount { get; init; }
    public int SurplusCount { get; init; }
    public int TagsScanned { get; init; }
    public int UnknownTags { get; init; }

    /// <summary>Number of products whose lifecycle state changed during the scan (e.g. Active → Sold).</summary>
    public int StateChangedCount { get; init; }

    /// <summary>
    /// Found / StockAtCount × 100, capped at 100 (1 decimal). 0 when StockAtCount is 0.
    /// Computed once per access — kept on the DTO to avoid drift between API + UI.
    /// </summary>
    public decimal MatchPercentage =>
        StockAtCount > 0 ? Math.Min(100m, Math.Round((decimal)FoundCount / StockAtCount * 100m, 1)) : 0m;

    // Gross weight totals per category — populated only by GetInventoryScanReportQuery.
    // The list query (GetInventoryStocksQuery) leaves these as 0 (not needed for list view).
    // StockGrossWeightTotal == FoundGrossWeightTotal + MissingGrossWeightTotal (by definition).
    public decimal StockGrossWeightTotal { get; init; }
    public decimal FoundGrossWeightTotal { get; init; }
    public decimal MissingGrossWeightTotal { get; init; }
    public decimal SurplusGrossWeightTotal { get; init; }

    /// <summary>Sum of gross weights of products counted in <see cref="StateChangedCount"/>.</summary>
    public decimal StateChangedGrossWeightTotal { get; init; }

    /// <summary>How the scan was performed (RFID vs QR).</summary>
    public InventoryScanType ScanType { get; init; }

    /// <summary>Lifecycle status — null for RFID rows; Open/Closed/Canceled for QR sessions.</summary>
    public InventoryStockStatus? Status { get; init; }

    /// <summary>Timestamp at which a QR session moved out of Open. Null for RFID and still-open sessions.</summary>
    public DateTime? ClosedAt { get; init; }

    /// <summary>True when the QR session was cancelled by the system (e.g. inactivity timeout).</summary>
    public bool AutoCanceled { get; init; }

    /// <summary>Cancellation reason; null when not cancelled.</summary>
    public CancelReason? CanceledReason { get; init; }

    /// <summary>
    /// Participants for this scan session. Populated for both RFID and QR scans.
    /// For RFID: single entry (the scan operator). For QR: one entry per joined user.
    /// </summary>
    public List<ParticipantSummaryDto> Participants { get; init; } = [];
}
