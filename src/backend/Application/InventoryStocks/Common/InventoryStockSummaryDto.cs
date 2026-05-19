namespace KuyumSmart.Application.InventoryStocks.Common;

public record InventoryStockSummaryDto
{
    public int Id { get; init; }
    public int StoreId { get; init; }
    public string StoreName { get; init; } = string.Empty;
    public string? Notes { get; init; }
    public DateTimeOffset Created { get; init; }

    public int StockAtCount { get; init; }
    public int FoundCount { get; init; }
    public int MissingCount { get; init; }
    public int SurplusCount { get; init; }
    public int TagsScanned { get; init; }
    public int UnknownTags { get; init; }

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
}
