using KuyumSmart.Application.Common.Models;
using KuyumSmart.Domain.ExchangeRates;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Application.Common.Interfaces.Services;

/// <summary>
/// Every price the application reads off the market feed.
/// </summary>
/// <remarks>
/// Four of these answer "what does this cost"; <see cref="GetPairSnapshotAsync"/> answers "and can we
/// believe it"; <see cref="GetLastKnownMetalGramRateAsync"/> answers "what's the newest we have, and
/// how old is it" — for the moment a screen must show something even though nothing here can be priced.
/// </remarks>
public interface IExchangeRateService
{
    /// <summary>
    /// Every feed's current reading on <paramref name="symbol"/>, judged, plus which one the counter
    /// would trade on. Covers all <see cref="CurrencyCode"/> members.
    /// </summary>
    /// <remarks>
    /// <para><b>Diagnostics, not pricing.</b> Callers that just want the number use
    /// <see cref="GetMetalRatesAsync"/> or <see cref="GetQuoteAsync"/>; this exists for the screens
    /// that have to explain why there is no number.</para>
    ///
    /// <para>"No usable rate" is an answer rather than a failure — it comes back as a
    /// <see cref="PairSnapshot"/> with no <see cref="PairSnapshot.Chosen"/> feed and the per-feed
    /// verdicts that say why, which is exactly what the health dashboard renders.</para>
    /// </remarks>
    /// <param name="symbol">The instrument to report on (e.g. HAS_ALTIN, GUMUS_TL, USD_TRY).</param>
    /// <param name="cancellationToken">Cancellation token</param>
    Task<PairSnapshot> GetPairSnapshotAsync(CurrencyCode symbol, CancellationToken cancellationToken = default);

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
    /// <para>Used for anything the shop trades as a finished article at the market's price — a stamped
    /// bar, a gram of silver — where the market's own bid and ask are the two prices. A minted coin is
    /// not one of them: it is priced from the shop's has multipliers at the has altın rate. Scrap goes through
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

    /// <summary>
    /// This pair's <b>newest</b> reading, whatever its age — or null if one was never written.
    /// </summary>
    /// <remarks>
    /// <para><b>To show, never to price.</b> <see cref="GetMetalGramRateAsync"/> refuses a row outside
    /// the freshness window, and it is right to: sealing quietly at a stale rate is the fault this
    /// module closed. But that left the screen unable to tell "no rate" from "a rate, but stale", so
    /// when the feed went silent it had nothing to offer the jeweler but an empty box.</para>
    ///
    /// <para>What comes back here is a suggestion the write path never reads. The screen shows it
    /// beside its age and a person confirms it. That confirmation — a stale figure a human accepted
    /// versus one used behind their back — is this method's whole reason to exist.</para>
    /// </remarks>
    Task<LastKnownMetalRate?> GetLastKnownMetalGramRateAsync(
        SettlementUnit metalUnit,
        DisplayCurrency currency,
        CancellationToken cancellationToken = default
    );
}
