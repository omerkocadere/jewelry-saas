namespace KuyumSmart.RateAgent.Data;

/// <summary>
/// Kur veri sağlayıcısı
/// </summary>
public enum Provider
{
    /// <summary>Harem Altın</summary>
    Harem = 1,

    /// <summary>Altınkaynak</summary>
    Altinkaynak = 2,
}

/// <summary>
/// Para birimi kodu
/// </summary>
public enum CurrencyCode
{
    /// <summary>Gold (XAU) to Turkish Lira</summary>
    XAU_TRY = 1,

    /// <summary>Gold (XAU) to US Dollar</summary>
    XAU_USD = 2,

    /// <summary>Silver (XAG) to Turkish Lira</summary>
    XAG_TRY = 3,

    /// <summary>Silver (XAG) to US Dollar</summary>
    XAG_USD = 4,

    /// <summary>US Dollar to Turkish Lira</summary>
    USD_TRY = 5,

    /// <summary>Euro to Turkish Lira</summary>
    EUR_TRY = 6,
}

public class ExchangeRate
{
    public int Id { get; set; }
    public Provider Provider { get; set; } // Harem, Altınkaynak
    public string CurrencyCode { get; set; } = string.Empty; // XAU_TRY, USD_TRY vb. (nvarchar(20))
    public decimal BuyingPrice { get; set; } // Alış fiyatı
    public decimal SellingPrice { get; set; } // Satış fiyatı
    public DateTimeOffset RateDate { get; set; } // Kur tarihi (datetimeoffset)
    public DateTimeOffset QueryDate { get; set; } // Sorgulama tarihi (datetimeoffset)
}

