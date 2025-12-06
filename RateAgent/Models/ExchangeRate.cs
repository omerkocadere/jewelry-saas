namespace RateAgent.Models;

/// <summary>
/// Currency exchange rate information from external sources.
/// Maps to KuyumSmart.dbo.ExchangeRates table.
/// </summary>
public class ExchangeRate
{
    /// <summary>
    /// Primary key.
    /// </summary>
    public int Id { get; set; }

    /// <summary>
    /// Data provider (Harem = 1, Altinkaynak = 2).
    /// </summary>
    public Provider Provider { get; set; }

    /// <summary>
    /// Currency pair code (e.g., XAU_TRY, XAG_TRY).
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
