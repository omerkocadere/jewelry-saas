using KuyumSmart.Domain.Products;

namespace KuyumSmart.Application.InventoryStocks.Common;

public record InventoryProductDto
{
    public int Id { get; init; }
    public string Code { get; init; } = string.Empty;
    public string? CustomBarcode { get; init; }
    public string? ShortCode { get; init; }
    public string CategoryName { get; init; } = string.Empty;
    public MetalType MetalType { get; init; }
    public Karat Purity { get; init; }
    public decimal? GrossWeight { get; init; }
    public decimal? NetWeight { get; init; }

    /// <summary>Signed CloudFront small-thumbnail URL. Null when the product has no image.</summary>
    public string? MainImageUrl { get; set; }
}
