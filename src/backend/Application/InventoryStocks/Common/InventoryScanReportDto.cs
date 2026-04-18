namespace KuyumSmart.Application.InventoryStocks.Common;

public record InventoryScanReportDto
{
    // Session info
    public int Id { get; init; }
    public string StoreName { get; init; } = string.Empty;
    public int StoreId { get; init; }
    public string? Notes { get; init; }
    public DateTimeOffset Created { get; init; }

    // Summary counts
    public int TotalActiveInStore { get; init; }
    public int TotalScanned { get; init; }
    public int FoundCount { get; init; }
    public int MissingCount { get; init; }
    public int SurplusCount { get; init; }
    public decimal MatchPercentage { get; init; }

    // Detail lists
    public List<InventoryProductDto> FoundProducts { get; init; } = [];
    public List<InventoryProductDto> MissingProducts { get; init; } = [];
    public List<InventoryProductDto> SurplusProducts { get; init; } = [];
}
