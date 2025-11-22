namespace KuyumSmart.Application.Products.Common;

/// <summary>
/// Data Transfer Object for Product/PurchaseOrder
/// Maps Domain entity to API contract
/// </summary>
public class ProductDto
{
    public int UrunId { get; set; }
    public string Kod { get; set; } = string.Empty;
    public string Ayar { get; set; } = string.Empty;
    public decimal GR { get; set; }
    public decimal Has { get; set; }
    public string Kategori { get; set; } = string.Empty;
    public decimal Fiyat { get; set; }
    public string? Fotograf { get; set; } // Base64 string for image
    public string ShortCode { get; set; } = string.Empty;
    public string Musteri { get; set; } = string.Empty;
}
