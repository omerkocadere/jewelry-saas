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
    /// Currency pair code (e.g., HAS_ALTIN, USD_TRY).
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

    /// <summary>
    /// The provider's own name for the instrument this row was read from — <c>ALTIN</c>,
    /// <c>GUMUSTRY</c>, <c>CEYREK_ESKI</c>. Null when the writer doesn't record it.
    /// </summary>
    /// <remarks>
    /// Nothing reads this to price anything; <see cref="CurrencyCode"/> is what the app matches on.
    /// It exists because the mapping from a feed symbol to a currency code is the one part of the
    /// pipeline no query could show: a rate arriving from the wrong symbol looks exactly like a rate
    /// arriving from the right one. Prod carried silver from a source that had stopped publishing a
    /// day earlier, and the row itself gave no way to see it.
    /// </remarks>
    public string? SourceSymbol { get; set; }
}
