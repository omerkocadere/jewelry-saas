using KuyumSmart.Application.InventoryStocks.Common;
using KuyumSmart.Domain.Products;

namespace KuyumSmart.Application.InventoryStocks.GetInventoryScanReport;

/// <summary>
/// Finest-grained scan aggregation row — one per (MetalType, Purity, Category) combination present
/// in the snapshot set. Returned by a single <c>Database.SqlQuery</c> and rolled up in memory into
/// both <see cref="PurityBreakdownDto"/> (by metal/purity) and <see cref="CategoryBreakdownDto"/>
/// (by category). Because every bucket is a SUM, the two rollups are exact partitions of the same
/// base — they can never disagree, and the snapshot is scanned once instead of once per dimension.
/// <para>Query-only projection: unmapped (materialized via <c>Database.SqlQuery</c>), never
/// persisted, never exposed on the API surface.</para>
/// </summary>
public sealed record ScanBreakdownRow : ScanBucketMetrics
{
    public MetalType MetalType { get; init; }
    public Karat Purity { get; init; }
    public int CategoryId { get; init; }
    public string CategoryName { get; init; } = string.Empty;
}
