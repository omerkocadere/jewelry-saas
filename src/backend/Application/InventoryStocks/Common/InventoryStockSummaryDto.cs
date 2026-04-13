namespace KuyumSmart.Application.InventoryStocks.Common;

public record InventoryStockSummaryDto
{
    public int Id { get; init; }
    public string StoreName { get; init; } = string.Empty;
    public string? Notes { get; init; }
    public DateTimeOffset Created { get; init; }
    public int ScannedCount { get; init; }

    // Snapshot values — null for records created before snapshot feature was introduced.
    public int? TotalActiveInStore { get; init; }
    public int? FoundCount { get; init; }
    public int? MissingCount { get; init; }
    public int? UnknownCount { get; init; }
    public decimal? MatchPercentage { get; init; }
}
