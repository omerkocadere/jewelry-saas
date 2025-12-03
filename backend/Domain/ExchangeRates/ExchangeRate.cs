namespace KuyumSmart.Domain.ExchangeRates;

/// <summary>
/// Currency exchange rate information from external sources.
/// </summary>
public class ExchangeRate : BaseEntity<int>
{
    /// <summary>
    /// Data provider.
    /// </summary>
    public Provider Provider { get; set; }

    /// <summary>
    /// Currency pair code (e.g., XAU_TRY, USD_TRY).
    /// </summary>
    public CurrencyCode CurrencyCode { get; set; }

    /// <summary>
    /// Buying (bid) price for the currency.
    /// </summary>
    public decimal BuyingPrice { get; set; }

    /// <summary>
    /// Selling (ask) price for the currency.
    /// </summary>
    public decimal SellingPrice { get; set; }

    /// <summary>
    /// The date/time when this rate was effective (from source).
    /// </summary>
    public DateTimeOffset RateDate { get; set; }

    /// <summary>
    /// The date/time when this rate was fetched/queried.
    /// </summary>
    public DateTimeOffset QueryDate { get; set; }
}
