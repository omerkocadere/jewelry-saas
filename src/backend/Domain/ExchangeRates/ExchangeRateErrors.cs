namespace KuyumSmart.Domain.ExchangeRates;

/// <summary>
/// Domain errors related to exchange rate operations.
/// </summary>
public static class ExchangeRateErrors
{
    /// <summary>
    /// Gold rate validation succeeded technically, but the result was rejected for business use
    /// (Harem data is stale or anomalous, and no valid Altinkaynak fallback is available —
    /// <see cref="KuyumSmart.Application.ExchangeRates.GetStatus.RateItem.Price"/> is null).
    /// </summary>
    public static readonly Error InvalidData = Error.ServiceUnavailable(
        "ExchangeRate.Query.InvalidData",
        "No operationally valid gold exchange rate is available right now."
    );

    /// <summary>
    /// Gold rate is unavailable at query time — products cannot be sorted by price.
    /// </summary>
    public static readonly Error GoldRateUnavailable = Error.ServiceUnavailable(
        "ExchangeRate.Query.GoldRateUnavailable",
        "Gold exchange rate is currently unavailable. Price sort cannot be applied."
    );

    /// <summary>
    /// No currency exchange rate record found for the given currency pair.
    /// </summary>
    public static Error CurrencyRateNotFound(CurrencyCode currencyCode) =>
        Error.NotFound(
            "ExchangeRate.Query.CurrencyNotFound",
            $"No exchange rate found for {currencyCode}.",
            (object)currencyCode
        );
}
