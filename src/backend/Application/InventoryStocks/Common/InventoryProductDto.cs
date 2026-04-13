namespace KuyumSmart.Application.InventoryStocks.Common;

public record InventoryProductDto
{
    public int Id { get; init; }
    public string Code { get; init; } = string.Empty;
    public string? CustomBarcode { get; init; }
    public string? ShortCode { get; init; }
    public string CategoryName { get; init; } = string.Empty;
    public string MetalType { get; init; } = string.Empty;
    public string Purity { get; init; } = string.Empty;
    public decimal? GrossWeight { get; init; }
    public decimal? NetWeight { get; init; }

    /// <summary>Signed CloudFront small-thumbnail URL. Null when the product has no image.</summary>
    public string? MainImageUrl { get; set; }
}
