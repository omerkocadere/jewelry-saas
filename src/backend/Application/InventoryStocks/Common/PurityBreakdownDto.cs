using KuyumSmart.Domain.Products;

namespace KuyumSmart.Application.InventoryStocks.Common;

public record PurityBreakdownDto
{
    public MetalType MetalType { get; init; }
    public Karat Purity { get; init; }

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
