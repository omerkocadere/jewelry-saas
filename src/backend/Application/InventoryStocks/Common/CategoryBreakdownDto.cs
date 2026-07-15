namespace KuyumSmart.Application.InventoryStocks.Common;

/// <summary>
/// Per-category rollup of a scan's snapshot buckets, grouped by the frozen
/// <c>CategoryId</c>/<c>CategoryName</c> on the snapshot rows. Populated for both QR and RFID scans
/// by <c>GetInventoryScanReportQuery</c>. Shares the twelve count/weight buckets with
/// <see cref="ScanBucketMetrics"/>; mirrors <see cref="PurityBreakdownDto"/> but keyed on category.
/// </summary>
public record CategoryBreakdownDto : ScanBucketMetrics
{
    public int CategoryId { get; init; }
    public string CategoryName { get; init; } = string.Empty;
}
