using KuyumSmart.Application.ExchangeRates.GetStatus;
using KuyumSmart.Domain.ExchangeRates;

namespace KuyumSmart.Application.Common.Interfaces.Services;

/// <summary>A validated rate value with its provider source.</summary>
/// <param name="Price">Validated <c>BuyingPrice</c> in the currency determined by the query context.</param>
/// <param name="Source">Provider that supplied this rate.</param>
/// <remarks>Unavailability is signalled by the outer nullable — when you have a <see cref="MetalRate"/>, both fields are always populated.</remarks>
public sealed record MetalRate(decimal Price, Provider Source);

/// <summary>
/// Metal gram rates returned by <see cref="IExchangeRateService.GetMetalRatesAsync"/>.
/// Rates are denominated in the <see cref="DisplayCurrency"/> requested by the caller
/// (e.g. <c>XAU_USD</c> when <c>DisplayCurrency.USD</c> is requested).
/// </summary>
public sealed record MetalRatesResult(MetalRate? Gold, MetalRate? Silver);

/// <summary>
/// Both sides of a validated quote, with where and when it came from.
/// </summary>
/// <param name="Buy">Provider's bid — what the shop pays, before its own margin.</param>
/// <param name="Sell">Provider's ask — what the shop charges, before its own margin.</param>
/// <param name="AsOf">
/// When the row was written. During an outage the newest quote can be minutes old, and a seller
/// deciding whether to trust it needs to see how old.
/// </param>
/// <remarks>
/// <b>Both sides, unlike <see cref="MetalRate"/>.</b> A gram rate needs only one because the shop's
/// own fineness supplies the other; a minted coin has no fineness to apply, so the market's two sides
/// are the two sides of the trade.
/// </remarks>
public sealed record Quote(decimal Buy, decimal Sell, Provider Source, DateTimeOffset AsOf);

/// <summary>
/// Service for retrieving current exchange rates with validation.
/// Implements the business logic previously in V_Rates SQL view.
/// </summary>
public interface IExchangeRateService
{
    /// <summary>
    /// Runs dual-provider cross-validation with anomaly detection for the given <paramref name="currencyCode"/>.
    /// Returns a <see cref="RateItem"/> containing provider statuses, price agreement, and the resolved
    /// operational rate. Covers all <see cref="CurrencyCode"/> members (precious-metal and fiat pairs).
    /// For product display prices prefer <see cref="GetMetalRatesAsync"/>.
    /// Always returns <see cref="Result{T}.IsSuccess"/> = <see langword="true"/> — check
    /// <see cref="RateItem.Price"/> for business-level validity (null means unavailable).
    /// </summary>
    /// <param name="currencyCode">Currency code to check (e.g. XAU_TRY, XAG_TRY, USD_TRY, EUR_TRY)</param>
    /// <param name="cancellationToken">Cancellation token</param>
    Task<Result<RateItem>> GetRateStatusAsync(CurrencyCode currencyCode, CancellationToken cancellationToken = default);

    /// <summary>
    /// Fetches validated metal gram rates for gold and silver directly in the requested
    /// <paramref name="currency"/> (e.g. <c>XAU_USD</c> + <c>XAG_USD</c> when <c>DisplayCurrency.USD</c>).
    /// No intermediate TRY conversion — uses the direct provider rate for each metal/currency pair.
    /// </summary>
    /// <param name="currency">Display currency requested by the caller.</param>
    /// <param name="cancellationToken">Cancellation token</param>
    /// <returns>
    /// A <see cref="MetalRatesResult"/> containing gold and silver gram rates
    /// in the requested currency. Null values mean the rate is unavailable or anomalous.
    /// </returns>
    Task<MetalRatesResult> GetMetalRatesAsync(DisplayCurrency currency, CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns conversion multipliers from each fiat currency to the specified <paramref name="target"/> currency.
    /// Each value is a factor such that <c>sourcePrice × factor = targetPrice</c>.
    /// Self-conversion (e.g. USD→USD) returns <c>1.0m</c>. Uses direct cross-rates (e.g. <c>EUR_USD</c>)
    /// when available — no intermediate TRY conversion.
    /// </summary>
    /// <param name="target">The display currency to convert into.</param>
    /// <param name="cancellationToken">Cancellation token</param>
    Task<IReadOnlyDictionary<DisplayCurrency, decimal?>> GetConversionRatesAsync(
        DisplayCurrency target,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// Both sides of the current quote for <paramref name="symbol"/>, or <c>null</c> when no provider
    /// has a usable one.
    /// </summary>
    /// <remarks>
    /// <para><b>Null is an ordinary answer, not a failure.</b> The row may be missing, stale past the
    /// freshness window, or zeroed by the provider — outcomes a shop sees often. The counter's
    /// response is the same for all three: no price is offered and the seller types one.</para>
    ///
    /// <para>Used for minted coins, where the market's own bid and ask are the price. Metals go
    /// through <see cref="GetMetalRatesAsync"/> instead: there the shop's fineness supplies the
    /// spread and only one side of the market is needed.</para>
    /// </remarks>
    Task<Quote?> GetQuoteAsync(CurrencyCode symbol, CancellationToken cancellationToken = default);
}
