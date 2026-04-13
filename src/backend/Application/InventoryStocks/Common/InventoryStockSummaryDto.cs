namespace KuyumSmart.Application.InventoryStocks.Common;

public record InventoryStockSummaryDto
{
    public int Id { get; init; }
    public string StoreName { get; init; } = string.Empty;
    public string? Notes { get; init; }
    public DateTimeOffset Created { get; init; }
    public int ScannedCount { get; init; }
    public int TotalActiveInStore { get; init; }
    public decimal MatchPercentage { get; init; }
}
