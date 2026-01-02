using System.Text.Json.Serialization;
using KuyumSmart.Domain.Products;

namespace KuyumSmart.Application.Products.Common;

public class ProductSummaryDto
{
    public int Id { get; set; }
    public string Code { get; set; } = string.Empty;
    public string? Purity { get; set; } = string.Empty;
    public decimal WeightInGrams { get; set; }
    public decimal? PureWeight { get; set; }
    public int CategoryId { get; set; }
    public string CategoryName { get; set; } = string.Empty;
    public ProductState State { get; set; }
    public bool IsPublic { get; set; }
    public decimal SellingWeight { get; set; }
    public decimal Price { get; set; }
    public string ShortCode { get; set; } = string.Empty;

    [JsonIgnore]
    public string? MainImageKey { get; set; }
    public string? MainImageUrl { get; set; }
    public int ImageCount { get; set; }
    public int StoreId { get; set; }
    public string StoreName { get; set; } = string.Empty;
}
