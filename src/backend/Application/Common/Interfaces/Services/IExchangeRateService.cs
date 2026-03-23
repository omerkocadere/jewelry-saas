using KuyumSmart.Application.Admin.Health;
using KuyumSmart.Domain.ExchangeRates;
using KuyumSmart.Domain.Products;

namespace KuyumSmart.Application.Common.Interfaces.Services;

/// <summary>A validated rate value with its provider source.</summary>
/// <param name="Price">
/// Validated price in TRY: <c>BuyingPrice</c> for precious metals, <c>SellingPrice</c> for fiat.
/// <c>null</c> when the rate is unavailable or anomalous.
/// </param>
/// <param name="Source">Provider that supplied this rate. <c>null</c> when the rate is unavailable.</param>
public sealed record RateInfo(decimal? Price, Provider? Source);

/// <summary>
/// Unified rate snapshot returned by <see cref="IExchangeRateService.GetDisplayRatesAsync"/>.
/// All entries are keyed by <see cref="CurrencyCode"/>. Convenience accessors (<see cref="Gold"/>,
/// <see cref="Silver"/>, <see cref="GetFiat"/>) cover the common call patterns without
/// callers needing to know the underlying currency codes.
/// </summary>
public sealed record DisplayRatesResult(IReadOnlyDictionary<CurrencyCode, RateInfo> Rates)
{
    /// <summary>Gold gram buying rate (XAU_TRY). <c>null</c> when unavailable.</summary>
    public RateInfo? Gold => Rates.GetValueOrDefault(CurrencyCode.XAU_TRY);

    /// <summary>Silver gram buying rate (XAG_TRY). <c>null</c> when unavailable.</summary>
    public RateInfo? Silver => Rates.GetValueOrDefault(CurrencyCode.XAG_TRY);

    /// <summary>
    /// Fiat selling rate for <paramref name="currency"/> (e.g. USD_TRY, EUR_TRY).
    /// Returns <c>null</c> for <see cref="DisplayCurrency.TRY"/> or when the rate is unavailable.
    /// </summary>
    /// <remarks>
    /// Keep in sync with <c>ExchangeRateService.MapToFiatCurrencyCode</c> — add a new case
    /// to both methods when a new fiat <see cref="DisplayCurrency"/> is introduced.
    /// </remarks>
    public RateInfo? GetFiat(DisplayCurrency currency) =>
        currency switch
        {
            DisplayCurrency.USD => Rates.GetValueOrDefault(CurrencyCode.USD_TRY),
            DisplayCurrency.EUR => Rates.GetValueOrDefault(CurrencyCode.EUR_TRY),
            DisplayCurrency.TRY => null, // no conversion needed — TRY is the base currency
            _ => throw new UnreachableException($"Unexpected DisplayCurrency value: {currency}"),
        };
}

/// <summary>
/// Service for retrieving current exchange rates with validation.
/// Implements the business logic previously in V_Rates SQL view.
/// </summary>
public interface IExchangeRateService
{
    /// <summary>
    /// Runs dual-provider cross-validation with anomaly detection for the given <paramref name="currencyCode"/>.
    /// Returns a full <see cref="CurrencyValidationResult"/> containing provider statuses, price agreement,
    /// and the resolved operational rate. Covers both precious-metal codes (XAU_TRY, XAG_TRY) and fiat
    /// codes (USD_TRY, EUR_TRY) — use this when you need the full validation detail (e.g. admin health
    /// dashboard). For product display prices prefer <see cref="GetDisplayRatesAsync"/>.
    /// Always returns <see cref="Result{T}.IsSuccess"/> = <see langword="true"/> — the inner
    /// <see cref="CurrencyValidationResult.IsValidForOperations"/> signal encodes business-level validity.
    /// Only infrastructure failures (e.g. DbContext errors) propagate as a <see cref="Result"/> failure.
    /// </summary>
    /// <param name="currencyCode">Currency to validate (e.g. XAU_TRY, XAG_TRY, USD_TRY, EUR_TRY)</param>
    /// <param name="cancellationToken">Cancellation token</param>
    Task<Result<CurrencyValidationResult>> ValidateExchangeRateAsync(
        CurrencyCode currencyCode,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// Fetches validated metal gram rates for all supported metals and — when
    /// <paramref name="currency"/> is not TRY — the corresponding fiat selling rate.
    /// </summary>
    /// <param name="currency">Display currency requested by the caller.</param>
    /// <param name="cancellationToken">Cancellation token</param>
    /// <returns>
    /// A <see cref="DisplayRatesResult"/> containing:
    /// <list type="bullet">
    ///   <item><see cref="DisplayRatesResult.Gold"/> and <see cref="DisplayRatesResult.Silver"/>:
    ///     null value means the rate is unavailable or rejected by cross-provider validation.</item>
    ///   <item><see cref="DisplayRatesResult.GetFiat"/>: null for TRY requests or when the fiat feed is unavailable.</item>
    /// </list>
    /// </returns>
    Task<DisplayRatesResult> GetDisplayRatesAsync(
        DisplayCurrency currency,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// Returns the TRY selling rate for each requested fiat currency.
    /// Returns 1.0m for TRY entries. Returns null for a currency if the rate is stale or unavailable.
    /// </summary>
    Task<IReadOnlyDictionary<DisplayCurrency, decimal?>> GetFiatTryRatesAsync(
        IEnumerable<DisplayCurrency> currencies,
        CancellationToken cancellationToken = default
    );
}
