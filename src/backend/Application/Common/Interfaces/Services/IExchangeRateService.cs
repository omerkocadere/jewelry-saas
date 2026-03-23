using KuyumSmart.Application.Admin.Health;
using KuyumSmart.Domain.ExchangeRates;
using KuyumSmart.Domain.Products;

namespace KuyumSmart.Application.Common.Interfaces.Services;

/// <summary>
/// Holds validated metal gram rates and the optional fiat conversion rate returned by
/// <see cref="IExchangeRateService.GetDisplayRatesAsync"/>.
/// <para>
/// <see cref="MetalRates"/> is keyed by <see cref="MetalType"/>. Adding a new metal (e.g. Platinum)
/// requires no change to this record — callers that only use existing keys continue to compile unmodified.
/// </para>
/// </summary>
/// <param name="MetalRates">
/// Validated gram buying rates per metal type. Null means the rate is unavailable or was
/// rejected by cross-provider validation. A missing key means the service does not support
/// that metal yet.
/// </param>
/// <param name="DisplayCurrencyRate">
/// Selling rate of the requested display currency in TRY.
/// Null when TRY was requested (no conversion needed) or when the fiat rate feed is unavailable.
/// </param>
public sealed record DisplayRatesResult(
    IReadOnlyDictionary<MetalType, decimal?> MetalRates,
    decimal? DisplayCurrencyRate
);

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
    Task<Result<CurrencyValidationResult>> GetExchangeRateValidationAsync(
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
    ///   <item><see cref="DisplayRatesResult.MetalRates"/>: one entry per supported metal;
    ///     null value means the rate is unavailable or rejected by cross-provider validation.</item>
    ///   <item><see cref="DisplayRatesResult.DisplayCurrencyRate"/>: null for TRY requests or when the fiat feed is stale/unavailable.</item>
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
