namespace KuyumSmart.RateAgent.Data;

public class Rate
{
    public int Id { get; set; }
    public string? Source { get; set; } // Harem, Altın Kaynak vb. (nullable)
    public string CurrencyCode { get; set; } = string.Empty; // ALT, GUM, USD vb. (nchar(3))
    public string CurrencyName { get; set; } = string.Empty; // Altın, Gümüş, Dolar vb.
    public decimal BuyingPrice { get; set; } // Alış fiyatı
    public decimal SellingPrice { get; set; } // Satış fiyatı
    public DateTimeOffset RateDate { get; set; } // Kur tarihi (datetimeoffset(7))
    public DateTimeOffset QueryDate { get; set; } // Sorgulama tarihi (datetimeoffset(7))
}

