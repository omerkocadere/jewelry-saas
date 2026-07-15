namespace KuyumSmart.Application.InventoryStocks.Common;

/// <summary>
/// Per-category rollup of a scan's snapshot buckets, grouped by the frozen
/// <c>CategoryId</c>/<c>CategoryName</c> on the snapshot rows. Populated for both QR and
/// RFID scans by <c>GetInventoryScanReportQuery</c> via a keyless <c>Database.SqlQuery</c>.
/// Mirrors <see cref="PurityBreakdownDto"/> but keyed on category instead of metal/purity.
/// </summary>
public record CategoryBreakdownDto
{
    public int CategoryId { get; init; }
    public string CategoryName { get; init; } = string.Empty;

    public int StockAtCount { get; init; }
    public decimal StockGrossWeight { get; init; }

    public int FoundCount { get; init; }
    public decimal FoundGrossWeight { get; init; }

    public int MissingCount { get; init; }
    public decimal MissingGrossWeight { get; init; }

    public int SurplusCount { get; init; }
    public decimal SurplusGrossWeight { get; init; }

    public int StateChangedCount { get; init; }
    public decimal StateChangedGrossWeight { get; init; }

    public int TagsScannedCount { get; init; }
    public decimal TagsScannedGrossWeight { get; init; }
}
