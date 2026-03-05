using System.Text.Json.Serialization;
using KuyumSmart.Domain.Products;

namespace KuyumSmart.Application.Products.Common;

public class ProductSummaryDto
{
    public int Id { get; set; }
    public string Code { get; set; } = string.Empty;
    public Karat Purity { get; set; }
    public decimal WeightInGrams { get; set; }

    /// <summary>
    /// Product cost as milyem (fineness) in decimal format (0.000-1.000).
    /// </summary>
    public decimal Cost { get; set; }

    /// <summary>
    /// Profit margin percentage (e.g., 15.00 for 15% markup).
    /// </summary>
    public decimal ProfitMargin { get; set; }

    public int CategoryId { get; set; }

    [JsonIgnore]
    public string CategoryCode { get; set; } = string.Empty;
    public string CategoryName { get; set; } = string.Empty;
    public ProductState State { get; set; }
    public bool IsPublic { get; set; }
    public decimal Price { get; set; }
    public string ShortCode { get; set; } = string.Empty;

    [JsonIgnore]
    public string? MainImageKey { get; set; }

    /// <summary>
    /// Main image URL variants. Populated after DB query via IS3ImageService.
    /// SmallUrl (max 100px longest-side) for table rows, MediumUrl (max 400px longest-side) for grid cards.
    /// </summary>
    public ProductImageDto? MainImage { get; set; }

    public int StoreId { get; set; }
    public string StoreName { get; set; } = string.Empty;

    /// <summary>
    /// Display currency for the <see cref="Price"/> field.
    /// Derived from the tenant's <see cref="DisplayCurrency"/> preference at query time.
    /// </summary>
    public DisplayCurrency CurrencyCode { get; set; } = DisplayCurrency.TRY;
}
