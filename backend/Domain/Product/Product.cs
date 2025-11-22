namespace KuyumSmart.Domain.Product;

public class Product : FullAuditableEntity<int>
{
    public string Kod { get; set; } = string.Empty;
    public string Ayar { get; set; } = string.Empty;
    public decimal GR { get; set; }
    public decimal Has { get; set; }
    public string Kategori { get; set; } = string.Empty;
    public decimal Fiyat { get; set; }
    public string Fotograf { get; set; } = string.Empty;
    public string ShortCode { get; set; } = string.Empty;
    public string Musteri { get; set; } = string.Empty;
}
