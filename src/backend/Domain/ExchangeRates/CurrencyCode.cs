namespace KuyumSmart.Domain.ExchangeRates;

/// <summary>
/// Supported currency pair codes for exchange rates.
/// </summary>
public enum CurrencyCode
{
    /// <summary>Gram based Gold (XAU) to Turkish Lira</summary>
    XAU_TRY = 1,

    /// <summary>Gram based Gold (XAU) to US Dollar</summary>
    XAU_USD = 2,

    /// <summary>Gram based Gold (XAU) to Euro</summary>
    XAU_EUR = 3,

    /// <summary>Gram based Silver (XAG) to Turkish Lira</summary>
    XAG_TRY = 4,

    /// <summary>Gram based Silver (XAG) to US Dollar</summary>
    XAG_USD = 5,

    /// <summary>Gram based Silver (XAG) to Euro</summary>
    XAG_EUR = 6,

    /// <summary>US Dollar to Turkish Lira</summary>
    USD_TRY = 7,

    /// <summary>Euro to Turkish Lira</summary>
    EUR_TRY = 8,

    /// <summary>US Dollar to Euro</summary>
    EUR_USD = 9,
}
