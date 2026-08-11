using KuyumSmart.Application.Common.UserNames;
using KuyumSmart.Domain.InventoryStocks;
using KuyumSmart.Domain.Products;

namespace KuyumSmart.Application.InventoryStocks.Common;

public record InventoryStockReportDto
{
    public int Id { get; init; }
    public int StoreId { get; init; }
    public string StoreName { get; init; } = string.Empty;

    /// <summary>Scan scope. Null = whole store; a value means only this category was counted (QR).</summary>
    public int? CategoryId { get; init; }

    /// <summary>Category name frozen at scan-open. Null = whole store (also for all RFID scans).</summary>
    public string? CategoryName { get; init; }

    /// <summary>Karat (ayar) scope. Null = all karats; a value means only that gold karat was counted.</summary>
    public Karat? Purity { get; init; }

    public string? Notes { get; init; }
    public DateTimeOffset Created { get; init; }

    public int? CreatedBy { get; init; }

    /// <summary>
    /// The scan creator's name and deleted-flag — but only when they also joined as a participant.
    /// Null otherwise, which is how an RFID scan run from the terminal reads: the report labels a
    /// blank creator as the terminal itself. Resolved after the query, so a departed creator keeps
    /// their name.
    /// </summary>
    public UserDisplay? Creator { get; init; }

    public InventoryScanType ScanType { get; init; }
    public InventoryStockStatus? Status { get; init; }
    public bool AutoCanceled { get; init; }
    public CancelReason? CanceledReason { get; init; }

    /// <summary>Timestamp at which a QR session moved out of Open. Null for RFID and still-open sessions.</summary>
    public DateTimeOffset? ClosedAt { get; init; }

    public int StockAtCount { get; init; }
    public int FoundCount { get; init; }
    public int MissingCount { get; init; }
    public int SurplusCount { get; init; }
    public int TagsScanned { get; init; }
    public int StateChangedCount { get; init; }

    /// <summary>Found / StockAtCount × 100, capped at 100 (1 decimal). 0 when StockAtCount is 0.</summary>
    public decimal MatchPercentage =>
        StockAtCount > 0 ? Math.Min(100m, Math.Round((decimal)FoundCount / StockAtCount * 100m, 1)) : 0m;

    // Gross weight totals — populated from entity columns (set at finalize time by SPs).
    // All are 0 for Open QR scans (not yet finalized).
    public decimal StockGrossWeightTotal { get; init; }
    public decimal FoundGrossWeightTotal { get; init; }
    public decimal MissingGrossWeightTotal { get; init; }
    public decimal SurplusGrossWeightTotal { get; init; }
    public decimal StateChangedGrossWeightTotal { get; init; }

    public List<ParticipantSummaryDto> Participants { get; init; } = [];

    public IReadOnlyList<PurityBreakdownDto> PurityBreakdowns { get; init; } = [];

    public IReadOnlyList<CategoryBreakdownDto> CategoryBreakdowns { get; init; } = [];
}
