namespace RateAgent.Models;

/// <summary>
/// Supported currency pair codes for exchange rates.
/// Must stay in sync with KuyumSmart.Domain.ExchangeRates.CurrencyCode — both write/read
/// the same integer column in the ExchangeRates table.
/// </summary>
public enum CurrencyCode
{
    /// <summary>Gold (XAU) to Turkish Lira - Has Altın</summary>
    XAU_TRY = 1,

    /// <summary>Gold (XAU) to US Dollar</summary>
    XAU_USD = 2,

    /// <summary>Gold (XAU) to Euro</summary>
    XAU_EUR = 3,

    /// <summary>Silver (XAG) to Turkish Lira - Gümüş</summary>
    XAG_TRY = 4,

    /// <summary>Silver (XAG) to US Dollar</summary>
    XAG_USD = 5,

    /// <summary>Silver (XAG) to Euro</summary>
    XAG_EUR = 6,

    /// <summary>US Dollar to Turkish Lira</summary>
    USD_TRY = 7,

    /// <summary>Euro to Turkish Lira</summary>
    EUR_TRY = 8,

    /// <summary>Euro to US Dollar (1 EUR = X USD)</summary>
    EUR_USD = 9,
}
