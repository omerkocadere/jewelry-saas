namespace KuyumSmart.Application.Products.Common;

using System.Text.Json.Serialization;

/// <summary>
/// Data Transfer Object for Product/PurchaseOrder
/// Maps Domain entity to API contract
/// </summary>
public class ProductDto : IStoredProcedureDto
{
    public int UrunId { get; set; }
    public string Kod { get; set; } = string.Empty;
    public string Ayar { get; set; } = string.Empty;
    public decimal GR { get; set; }
    public decimal Has { get; set; }
    public string Kategori { get; set; } = string.Empty;
    public decimal Fiyat { get; set; }
    public string Aciklama { get; set; } = string.Empty;
    public decimal Kur { get; set; }

    // Internal: Binary data from database (not serialized to JSON)
    [JsonIgnore]
    public byte[]? Fotograf { get; set; }

    // API: Base64-encoded image for frontend consumption
    public string? FotografBase64 => Fotograf != null ? Convert.ToBase64String(Fotograf) : null;

    public string ShortCode { get; set; } = string.Empty;
    public string Musteri { get; set; } = string.Empty;
}
