namespace KuyumSmart.Domain.Products;

public class Product : BaseEntity<int>
{
    public string Kod { get; set; } = string.Empty;
    public string Ayar { get; set; } = string.Empty;
    public decimal GR { get; set; }
    public decimal Has { get; set; }
    public string Kategori { get; set; } = string.Empty;
    public decimal Fiyat { get; set; }
    public byte[]? Fotograf { get; set; } // varbinary from database
    public string ShortCode { get; set; } = string.Empty;
    public string Musteri { get; set; } = string.Empty;
}
