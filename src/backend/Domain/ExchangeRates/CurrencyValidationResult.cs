namespace KuyumSmart.Domain.ExchangeRates;

/// <summary>
/// Result of cross-provider currency validation.
/// Contains rates from both providers and validation details.
/// </summary>
public record CurrencyValidationResult
{
    /// <summary>
    /// Exchange rate from Harem provider (null if unavailable or stale).
    /// </summary>
    public ExchangeRate? HaremRate { get; init; }

    /// <summary>
    /// Exchange rate from Altinkaynak provider (null if unavailable or stale).
    /// </summary>
    public ExchangeRate? AltinkaynakRate { get; init; }

    /// <summary>
    /// The validated best price after cross-provider comparison and anomaly detection.
    /// </summary>
    public decimal BestPrice { get; init; }

    /// <summary>
    /// Which provider was selected as the source of BestPrice.
    /// </summary>
    public Provider PreferredProvider { get; init; }

    /// <summary>
    /// Whether both providers agreed on the price (within 20 TL threshold).
    /// </summary>
    public bool ProvidersAgree { get; init; }

    /// <summary>
    /// Price difference between providers (null if only one provider available).
    /// </summary>
    public decimal? PriceDifference { get; init; }
}
