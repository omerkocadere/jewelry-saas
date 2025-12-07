namespace KuyumSmart.Domain.ExchangeRates;

/// <summary>
/// External data providers for exchange rates.
/// </summary>
public enum Provider
{
    /// <summary>No provider selected (invalid state)</summary>
    None = 0,

    /// <summary>Harem Altın</summary>
    Harem = 1,

    /// <summary>Altınkaynak</summary>
    Altinkaynak = 2,
}
