namespace KuyumSmart.Domain.ExchangeRates;

/// <summary>
/// Domain errors related to exchange rate operations.
/// </summary>
public static class ExchangeRateErrors
{
    /// <summary>
    /// The price difference between Harem and AltinKaynak sources exceeds the acceptable threshold (20 units).
    /// </summary>
    public static readonly Error PriceDifferenceTooHigh = Error.Problem(
        "ExchangeRate.Validation.PriceDifferenceTooHigh",
        "Exchange rate validation failed: price difference between sources exceeds acceptable threshold."
    );

    /// <summary>
    /// The exchange rate data is stale (older than 15 minutes).
    /// </summary>
    public static readonly Error RatesStale = Error.Problem(
        "ExchangeRate.Validation.RatesStale",
        "Exchange rate data is outdated. Please try again later."
    );

    /// <summary>
    /// Exchange rates are currently unavailable (no data found).
    /// </summary>
    public static readonly Error RatesUnavailable = Error.NotFound(
        "ExchangeRate.Query.RatesUnavailable",
        "Exchange rates are currently unavailable."
    );

    /// <summary>
    /// Single source rate deviates significantly from historical average (anomaly detected).
    /// </summary>
    public static readonly Error AnomalousPriceDetected = Error.Problem(
        "ExchangeRate.Validation.AnomalousPriceDetected",
        "Exchange rate anomaly detected: current rate deviates significantly from historical average."
    );

    /// <summary>
    /// Gold rate validation succeeded technically, but the result was rejected for business use
    /// (providers disagree, data is stale, or anomaly detected — <see cref="CurrencyValidationResult.IsValidForOperations"/> is false).
    /// </summary>
    public static readonly Error InvalidData = Error.Problem(
        "ExchangeRate.Query.InvalidData",
        "No operationally valid gold exchange rate is available right now."
    );

    /// <summary>
    /// No currency exchange rate record found for the given currency pair.
    /// </summary>
    public static Error CurrencyRateNotFound(CurrencyCode currencyCode) =>
        Error.NotFound("ExchangeRate.Query.CurrencyNotFound", $"No exchange rate found for {currencyCode}.");
}
