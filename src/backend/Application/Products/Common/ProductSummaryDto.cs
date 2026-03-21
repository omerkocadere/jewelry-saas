using System.Text.Json.Serialization;
using KuyumSmart.Domain.Products;

namespace KuyumSmart.Application.Products.Common;

public class ProductSummaryDto
{
    public int Id { get; set; }
    public string Code { get; set; } = string.Empty;

    /// <summary>Determines how the selling price is calculated.</summary>
    public PricingMode PricingMode { get; set; }
    public MetalType MetalType { get; set; }

    /// <summary>Gold karat purity. Null for FixedCost products.</summary>
    public Karat? Purity { get; set; }

    /// <summary>Physical scale weight in grams (tartı ağırlığı). Shown on labels. Null for FixedCost products.</summary>
    public decimal? GrossWeight { get; set; }

    /// <summary>Net weight in grams used for all calculations (price, pure-gold grams). Null for FixedCost products.</summary>
    public decimal? NetWeight { get; set; }

    /// <summary>
    /// Workmanship (işçilik katsayısı) stored in the database.
    /// Computed Cost = Workmanship + KaratFineness.GetFineness(Purity).
    /// Null for FixedCost products.
    /// </summary>
    public decimal? Workmanship { get; set; }

    /// <summary>
    /// Fixed cost basis (maliyet fiyatı) in <see cref="FixedCostCurrency"/>.
    /// Null for MetalRate products.
    /// </summary>
    public decimal? FixedCost { get; set; }

    /// <summary>
    /// Currency in which <see cref="FixedCost"/> is denominated.
    /// Null for MetalRate products.
    /// </summary>
    public DisplayCurrency? FixedCostCurrency { get; set; }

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
