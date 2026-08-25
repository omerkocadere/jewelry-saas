using KuyumSmart.Application.ExchangeRates.GetStatus;
using KuyumSmart.Domain.ExchangeRates;
using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Application.Common.Interfaces.Services;

/// <summary>A validated rate value with its provider source.</summary>
/// <param name="Price">Validated <c>BuyingPrice</c> in the currency determined by the query context.</param>
/// <param name="Source">Provider that supplied this rate.</param>
/// <remarks>Unavailability is signalled by the outer nullable — when you have a <see cref="MetalRate"/>, both fields are always populated.</remarks>
public sealed record MetalRate(decimal Price, Provider Source);

/// <summary>
/// Metal gram rates returned by <see cref="IExchangeRateService.GetMetalRatesAsync"/>.
/// Rates are denominated in the <see cref="DisplayCurrency"/> requested by the caller
/// (e.g. <c>HAS_USD</c> when <c>DisplayCurrency.USD</c> is requested).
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
/// <para><b>Both sides, unlike <see cref="MetalRate"/>.</b> Scrap needs only one, because the shop's
/// buying and selling fineness are what separate the two sides of that trade. Anything the shop does
/// not re-fine has no fineness to apply — a minted coin, a 24-karat bar — and there the market's two
/// sides <i>are</i> the two sides of the trade.</para>
/// </remarks>
public sealed record Quote(decimal Buy, decimal Sell, Provider Source, DateTimeOffset AsOf)
{
    /// <summary>The side of this quote the trade reads.</summary>
    /// <remarks>
    /// The mapping is the shop's, not the provider's: when the shop <see cref="ValuationSide.Buy"/>s,
    /// it pays the provider's bid. Every valuable priced off a two-sided quote picks its side the same
    /// way, so the rule lives here rather than being spelled out once per kind.
    /// </remarks>
    public decimal For(ValuationSide side) => side == ValuationSide.Buy ? Buy : Sell;
}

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
    /// <param name="currencyCode">Currency code to check (e.g. HAS_ALTIN, GUMUS_TL, USD_TRY, EUR_TRY)</param>
    /// <param name="cancellationToken">Cancellation token</param>
    Task<Result<RateItem>> GetRateStatusAsync(CurrencyCode currencyCode, CancellationToken cancellationToken = default);

    /// <summary>
    /// Fetches validated metal gram rates for gold and silver directly in the requested
    /// <paramref name="currency"/> (e.g. <c>HAS_USD</c> + <c>XAG_USD</c> when <c>DisplayCurrency.USD</c>).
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
    /// <para>Used for anything the shop trades as a finished article — a minted coin, a stamped bar —
    /// where the market's own bid and ask are the two prices. Scrap goes through
    /// <see cref="GetMetalRatesAsync"/> instead: there the shop's own buying and selling fineness
    /// supply the spread, and applying the market's on top would charge it twice.</para>
    /// </remarks>
    Task<Quote?> GetQuoteAsync(CurrencyCode symbol, CancellationToken cancellationToken = default);

    /// <summary>
    /// The gram rate money converts into <paramref name="metalUnit"/> at — has altın for
    /// <see cref="SettlementUnit.PureGoldGram"/>, fine silver for <see cref="SettlementUnit.PureSilverGram"/>.
    /// </summary>
    /// <remarks>
    /// <para><b>The one door for money ↔ metal-gram conversion, and it exists so there is only one.</b>
    /// A debt carried in grams is settled in grams, so the figure the seller reads out loud at the
    /// counter and the figure the completing handler writes to the ledger have to be the same number.
    /// They were not: the screen priced the conversion off the <i>bar</i> quote
    /// (<c>GRAM_ALTIN</c>, a manufactured product) while the handler used the <i>has</i> rate
    /// (<c>HAS_ALTIN</c>, the metal) — 0.6% apart, which on a 100.000 TL residual is ~0.09 g the
    /// customer never agreed to.</para>
    ///
    /// <para><b>Has, not bullion.</b> <see cref="SettlementUnit.PureGoldGram"/> is fine gold by
    /// definition, so a gram bar's own quote is the wrong instrument no matter how close it trades.
    /// Callers that want a bar's price want <see cref="GetQuoteAsync"/>.</para>
    ///
    /// <para><c>null</c> is an ordinary answer — the feed is down or the rate is anomalous. A caller
    /// writing a ledger entry must refuse; a caller drawing a preview leaves the figure blank.</para>
    /// </remarks>
    /// <param name="metalUnit">A weight unit. Money units are a programmer error, not a runtime case.</param>
    /// <param name="currency">The money being converted from.</param>
    /// <exception cref="ArgumentException"><paramref name="metalUnit"/> is a currency, not a weight.</exception>
    Task<MetalRate?> GetMetalGramRateAsync(
        SettlementUnit metalUnit,
        DisplayCurrency currency,
        CancellationToken cancellationToken = default
    );
}
