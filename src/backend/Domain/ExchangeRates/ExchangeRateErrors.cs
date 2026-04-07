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
}
