using System.Diagnostics;
using KuyumSmart.Domain.Products;

namespace KuyumSmart.Domain.ExchangeRates;

/// <summary>
/// Which instrument answers a pricing question — the single place that decides what a metal in a
/// given money, or one money in another, is quoted as.
/// </summary>
/// <remarks>
/// <para><b>It lives in Domain because getting it wrong is a pricing error, not a plumbing one.</b>
/// This mapping used to exist twice, character-for-character, in the rate service and in the status
/// query handler. Two copies of a table like this do not stay equal: whichever one a later change
/// misses starts quoting a different instrument, and both readings look like prices, so nothing
/// downstream can tell them apart. The tests behind this file are the reason the copies are gone.</para>
///
/// <para><b>Has, never bullion.</b> Gold resolves to <see cref="CurrencyCode.HAS_ALTIN"/> and its
/// currency siblings — the metal — not <see cref="CurrencyCode.GRAM_ALTIN"/>, which is a manufactured
/// bar with its own wider market. Callers that genuinely want a bar's price ask for that code by name.</para>
/// </remarks>
public static class RatePairs
{
    /// <summary>
    /// The instrument one gram of <paramref name="metal"/> is quoted as in <paramref name="currency"/>.
    /// </summary>
    /// <exception cref="UnreachableException">
    /// The pair is not one a provider quotes. Every combination of the two enums is covered, so this
    /// fires only if a member is added to either without being priced here.
    /// </exception>
    public static CurrencyCode ForMetal(MetalType metal, DisplayCurrency currency) =>
        (metal, currency) switch
        {
            (MetalType.Gold, DisplayCurrency.TRY) => CurrencyCode.HAS_ALTIN,
            (MetalType.Gold, DisplayCurrency.USD) => CurrencyCode.HAS_USD,
            (MetalType.Gold, DisplayCurrency.EUR) => CurrencyCode.HAS_EUR,
            (MetalType.Silver, DisplayCurrency.TRY) => CurrencyCode.GUMUS_TL,
            (MetalType.Silver, DisplayCurrency.USD) => CurrencyCode.XAG_USD,
            (MetalType.Silver, DisplayCurrency.EUR) => CurrencyCode.XAG_EUR,
            _ => throw new UnreachableException($"No metal rate for {metal}/{currency}"),
        };

    /// <summary>
    /// The stored pair that prices <paramref name="from"/> in <paramref name="to"/>, and whether the
    /// stored figure has to be reciprocated to point that way.
    /// </summary>
    /// <remarks>
    /// Pairs are stored one way round only — <c>USD_TRY</c> is "1 USD = X TRY" and there is no
    /// <c>TRY_USD</c> row to read. <paramref name="Invert"/> is how the other direction is served
    /// without storing the same number twice and letting the two drift.
    /// </remarks>
    /// <exception cref="UnreachableException">
    /// <paramref name="from"/> equals <paramref name="to"/>, or the pair is not quoted. Self-conversion
    /// is the caller's to answer — it is 1, not a rate to look up.
    /// </exception>
    public static (CurrencyCode Code, bool Invert) ForCross(DisplayCurrency from, DisplayCurrency to) =>
        (from, to) switch
        {
            (DisplayCurrency.USD, DisplayCurrency.TRY) => (CurrencyCode.USD_TRY, false),
            (DisplayCurrency.TRY, DisplayCurrency.USD) => (CurrencyCode.USD_TRY, true),

            (DisplayCurrency.EUR, DisplayCurrency.TRY) => (CurrencyCode.EUR_TRY, false),
            (DisplayCurrency.TRY, DisplayCurrency.EUR) => (CurrencyCode.EUR_TRY, true),

            (DisplayCurrency.EUR, DisplayCurrency.USD) => (CurrencyCode.EUR_USD, false),
            (DisplayCurrency.USD, DisplayCurrency.EUR) => (CurrencyCode.EUR_USD, true),

            _ => throw new UnreachableException($"No cross-rate for {from} → {to}"),
        };
}
