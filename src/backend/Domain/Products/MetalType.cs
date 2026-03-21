namespace KuyumSmart.Domain.Products;

/// <summary>
/// The precious metal used in the product.
/// Determines which gram rate (gold vs. silver) is used in price calculation.
/// </summary>
public enum MetalType
{
    /// <summary>Gold — uses <see cref="ExchangeRates.CurrencyCode.XAU_TRY"/> gram rate.</summary>
    Gold = 0,

    /// <summary>Silver — uses <see cref="ExchangeRates.CurrencyCode.XAG_TRY"/> gram rate.</summary>
    Silver = 1,
}
