namespace RateAgent.Models;

/// <summary>
/// Supported currency pair codes for exchange rates.
/// </summary>
public enum CurrencyCode
{
    /// <summary>Gold (XAU) to Turkish Lira - Has Altın</summary>
    XAU_TRY = 1,

    /// <summary>Gold (XAU) to US Dollar</summary>
    XAU_USD = 2,

    /// <summary>Silver (XAG) to Turkish Lira - Gümüş</summary>
    XAG_TRY = 3,

    /// <summary>Silver (XAG) to US Dollar</summary>
    XAG_USD = 4,

    /// <summary>US Dollar to Turkish Lira</summary>
    USD_TRY = 5,

    /// <summary>Euro to Turkish Lira</summary>
    EUR_TRY = 6,
}
