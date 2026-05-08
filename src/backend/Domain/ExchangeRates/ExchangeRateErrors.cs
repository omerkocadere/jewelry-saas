namespace KuyumSmart.Domain.ExchangeRates;

/// <summary>
/// Domain errors related to exchange rate operations.
/// </summary>
public static class ExchangeRateErrors
{
    /// <summary>
    /// Gold rate is unavailable at query time — products cannot be sorted by price.
    /// </summary>
    public static readonly Error GoldRateUnavailable = Error.ServiceUnavailable(
        "ExchangeRate.Query.GoldRateUnavailable",
        "Gold exchange rate is currently unavailable. Price sort cannot be applied."
    );

    /// <summary>
    /// Silver rate is unavailable at query time — products cannot be sorted by price.
    /// </summary>
    public static readonly Error SilverRateUnavailable = Error.ServiceUnavailable(
        "ExchangeRate.Query.SilverRateUnavailable",
        "Silver exchange rate is currently unavailable. Price sort cannot be applied."
    );

    /// <summary>
    /// One or more fiat conversion rates are unavailable — sold price range filter or price sort cannot be applied.
    /// </summary>
    public static readonly Error ConversionRatesUnavailable = Error.ServiceUnavailable(
        "ExchangeRate.Query.ConversionRatesUnavailable",
        "Currency conversion rates are currently unavailable. Price operation cannot be applied."
    );
}
