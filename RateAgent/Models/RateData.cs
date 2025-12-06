namespace RateAgent.Models;

/// <summary>
/// Internal DTO for passing rate data between fetchers and workers.
/// </summary>
public sealed record RateData
{
    /// <summary>
    /// Data provider.
    /// </summary>
    public required Provider Provider { get; init; }

    /// <summary>
    /// Currency pair code.
    /// </summary>
    public required CurrencyCode CurrencyCode { get; init; }

    /// <summary>
    /// Buying (bid) price.
    /// </summary>
    public required decimal BuyingPrice { get; init; }

    /// <summary>
    /// Selling (ask) price.
    /// </summary>
    public required decimal SellingPrice { get; init; }

    /// <summary>
    /// Rate effective date from source.
    /// </summary>
    public required DateTimeOffset RateDate { get; init; }

    /// <summary>
    /// Query timestamp with local timezone offset.
    /// </summary>
    public required DateTimeOffset QueryDate { get; init; }

    /// <summary>
    /// Creates an ExchangeRate entity from this DTO.
    /// </summary>
    public ExchangeRate ToEntity() =>
        new()
        {
            Provider = Provider,
            CurrencyCode = CurrencyCode,
            BuyingPrice = BuyingPrice,
            SellingPrice = SellingPrice,
            RateDate = RateDate,
            QueryDate = QueryDate,
        };
}
