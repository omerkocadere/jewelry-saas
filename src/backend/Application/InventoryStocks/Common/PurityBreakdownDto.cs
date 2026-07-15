using KuyumSmart.Domain.Products;

namespace KuyumSmart.Application.InventoryStocks.Common;

/// <summary>
/// Per-(metal, purity) rollup of a scan's snapshot buckets. Shares the twelve count/weight
/// buckets with <see cref="ScanBucketMetrics"/>; adds only the grouping key.
/// </summary>
public record PurityBreakdownDto : ScanBucketMetrics
{
    public MetalType MetalType { get; init; }
    public Karat Purity { get; init; }
}
