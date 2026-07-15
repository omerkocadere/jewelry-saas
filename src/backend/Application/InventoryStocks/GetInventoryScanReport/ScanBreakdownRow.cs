using KuyumSmart.Domain.Products;

namespace KuyumSmart.Application.InventoryStocks.GetInventoryScanReport;

/// <summary>
/// Finest-grained scan aggregation row — one per (MetalType, Purity, Category) combination present
/// in the snapshot set. Returned by a single <c>Database.SqlQuery</c> and rolled up in memory into
/// both <see cref="Common.PurityBreakdownDto"/> (by metal/purity) and
/// <see cref="Common.CategoryBreakdownDto"/> (by category). Because every bucket is a SUM, the two
/// rollups are exact partitions of the same base — they can never disagree, and the snapshot is
/// scanned once instead of once per breakdown dimension.
/// <para>Query-only projection: never persisted, never exposed on the API surface.</para>
/// </summary>
public sealed record ScanBreakdownRow
{
    public MetalType MetalType { get; init; }
    public Karat Purity { get; init; }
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
