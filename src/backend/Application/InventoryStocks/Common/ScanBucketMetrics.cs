namespace KuyumSmart.Application.InventoryStocks.Common;

/// <summary>
/// The twelve count/weight buckets a scan aggregation carries — one <c>Count</c>/<c>GrossWeight</c>
/// pair per scan result kind (Stock, Found, Missing, Surplus, StateChanged, TagsScanned). Defined
/// once here and shared by the finest-grain query row (<c>ScanBreakdownRow</c>) and both breakdown
/// DTOs (<see cref="PurityBreakdownDto"/>, <see cref="CategoryBreakdownDto"/>), which differ only in
/// their grouping key.
/// </summary>
public abstract record ScanBucketMetrics
{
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
