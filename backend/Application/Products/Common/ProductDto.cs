namespace KuyumSmart.Application.Products.Common;

/// <summary>
/// Data Transfer Object for Product.
/// Contains calculated fields like Price (UnitPrice × ExchangeRate).
/// </summary>
public class ProductDto
{
    /// <summary>
    /// Product unique identifier.
    /// </summary>
    public int Id { get; set; }

    /// <summary>
    /// Product code/SKU.
    /// </summary>
    public string Code { get; set; } = string.Empty;

    /// <summary>
    /// Gold purity/karat (e.g., "14K", "18K").
    /// </summary>
    public string Purity { get; set; } = string.Empty;

    /// <summary>
    /// Total weight in grams.
    /// </summary>
    public decimal WeightInGrams { get; set; }

    /// <summary>
    /// Pure gold weight in grams.
    /// </summary>
    public decimal PureWeight { get; set; }

    /// <summary>
    /// Product category.
    /// </summary>
    public string Category { get; set; } = string.Empty;

    /// <summary>
    /// Unit price (base price from database).
    /// </summary>
    public decimal UnitPrice { get; set; }

    /// <summary>
    /// Calculated price (UnitPrice × ExchangeRate).
    /// </summary>
    public decimal Price { get; set; }

    /// <summary>
    /// Current gold exchange rate used for price calculation.
    /// </summary>
    public decimal ExchangeRate { get; set; }

    /// <summary>
    /// Product description/notes.
    /// </summary>
    public string Description { get; set; } = string.Empty;

    /// <summary>
    /// Product image as base64-encoded string.
    /// </summary>
    public string? ImageBase64 { get; set; }

    /// <summary>
    /// Unique short code for quick lookup.
    /// </summary>
    public string ShortCode { get; set; } = string.Empty;

    /// <summary>
    /// Tenant (store owner) name.
    /// </summary>
    public string TenantName { get; set; } = string.Empty;
}
