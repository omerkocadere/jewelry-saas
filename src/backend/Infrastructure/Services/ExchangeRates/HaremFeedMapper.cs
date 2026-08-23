using System.Globalization;
using System.Text.Json;
using KuyumSmart.Domain.ExchangeRates;

namespace KuyumSmart.Infrastructure.Services.ExchangeRates;

/// <summary>One quote lifted out of a price feed, in the units this system stores.</summary>
/// <param name="RateDate">When the market moved, as the feed reports it — not when we looked.</param>
public sealed record FeedQuote(CurrencyCode CurrencyCode, decimal Bid, decimal Ask, DateTimeOffset RateDate);

/// <summary>
/// Translates a Harem Altın price payload into <see cref="ExchangeRate"/> quotes.
/// </summary>
/// <remarks>
/// <para><b>The feed mixes units.</b> Turkish gold is quoted per gram (<c>ALTIN</c>, "has fiyatı")
/// while the international symbols (<c>XAUUSD</c>, <c>XAUEUR</c>) are per troy ounce.
/// <see cref="ExchangeRate.BuyingPrice"/> is read straight back as a gram rate by
/// <c>ExchangeRateService.GetMetalRatesAsync</c>, so an unconverted ounce misprices every product and
/// every tender by a factor of 31 — and still looks like a price. Everything here is normalised to
/// <b>price per gram</b> for metals and to the quoted pair for currencies.</para>
///
/// <para>Silver is the exception that is not converted but re-sourced: the feed's <c>XAGUSD</c> ounce
/// price does not reconcile with its own <c>GUMTRY ÷ USDTRY</c>, while <c>GUMUSD</c> does. The gram
/// quote wins.</para>
///
/// <para><b>Symbols are matched, categories are never read.</b> The same <c>ALTIN</c> arrived as
/// <c>MADEN</c> in one capture and <c>GRAM ALTIN</c> in another; a coin sat under <c>SARRAFIYE</c> in
/// one and <c>DOVIZ</c> in the other. The grouping is the provider's presentation and it moves. The
/// symbol is the identifier and it does not.</para>
///
/// <para>Pure and total — no clock, no database, no HTTP. That is what lets the unit trap be pinned by
/// tests that need none of those, and it is why this lives apart from whoever fetches the payload.</para>
/// </remarks>
public static class HaremFeedMapper
{
    /// <summary>Grams in a troy ounce. The whole reason this class exists.</summary>
    private const decimal GramsPerTroyOunce = 31.1034768m;

    /// <summary>Feed symbols that are already a per-gram or per-unit price for a pair we store.</summary>
    /// <remarks>
    /// <para>Minted coins sit here too: they are quoted per piece in lira, which is already the unit
    /// stored, so they need no conversion and no separate pass. Three carry the provider's name for
    /// our coin — <c>TEK</c> is the full coin, <c>ATA5</c> the beşibirlik, and gremse is spelled with
    /// an extra e.</para>
    ///
    /// <para><b>Only the plain coin symbols.</b> The payload also carries <c>DS_</c>-prefixed rows
    /// restating the same coins as a has-gram equivalent, a workmanship figure, or a mirror of the
    /// price. Two captures disagreed about which of those exist and what they hold: one had both an
    /// <c>_alis</c> and a <c>_satis</c> variant, the other only <c>_satis</c>, and some <c>_TL_</c>
    /// rows held a gram figure where others held lira. The plain symbol was present and consistent in
    /// both, and its bid/ask already say everything the counter needs.</para>
    ///
    /// <para><b>Deliberately absent: <c>AYAR22</c>, <c>AYAR14</c>, <c>KULCEALTIN</c>.</b> The provider
    /// publishes no scrap price at all. Those three quote something else — finished 22K and 14K, and
    /// bullion — and reading them as scrap would have the shop selling scrap at jewelry prices. What a
    /// shop pays for scrap stays its own milyem, on its valuation settings.</para>
    /// </remarks>
    private static readonly Dictionary<string, CurrencyCode> AsQuoted = new(StringComparer.OrdinalIgnoreCase)
    {
        ["ALTIN"] = CurrencyCode.XAU_TRY, // "has fiyatı" — TRY per gram of fine gold
        ["GUMTRY"] = CurrencyCode.XAG_TRY,
        ["GUMUSD"] = CurrencyCode.XAG_USD, // per gram, and the only silver quote that cross-checks
        ["USDTRY"] = CurrencyCode.USD_TRY,
        ["EURTRY"] = CurrencyCode.EUR_TRY,
        ["EURUSD"] = CurrencyCode.EUR_USD,

        // Sarrafiye — TRY per coin. No reşat or hamit: the provider does not quote them.
        ["CEYREK_ESKI"] = CurrencyCode.CEYREK_ESKI,
        ["CEYREK_YENI"] = CurrencyCode.CEYREK_YENI,
        ["YARIM_ESKI"] = CurrencyCode.YARIM_ESKI,
        ["YARIM_YENI"] = CurrencyCode.YARIM_YENI,
        ["TEK_ESKI"] = CurrencyCode.TAM_ESKI,
        ["TEK_YENI"] = CurrencyCode.TAM_YENI,
        ["ATA_ESKI"] = CurrencyCode.ATA_ESKI,
        ["ATA_YENI"] = CurrencyCode.ATA_YENI,
        ["GREMESE_ESKI"] = CurrencyCode.GREMSE_ESKI,
        ["GREMESE_YENI"] = CurrencyCode.GREMSE_YENI,
        ["ATA5_ESKI"] = CurrencyCode.BESIBIRLIK_ESKI,
        ["ATA5_YENI"] = CurrencyCode.BESIBIRLIK_YENI,
    };

    /// <summary>Feed symbols quoted per troy ounce, which have to be divided down to a gram.</summary>
    private static readonly Dictionary<string, CurrencyCode> PerOunce = new(StringComparer.OrdinalIgnoreCase)
    {
        ["XAUUSD"] = CurrencyCode.XAU_USD,
        ["XAUEUR"] = CurrencyCode.XAU_EUR,
    };

    /// <summary>
    /// Every quote the payload carries for a pair this system stores, normalised.
    /// </summary>
    /// <remarks>
    /// Returns empty rather than throwing on malformed input: the feed is someone else's uptime, and a
    /// parse failure must not take the caller down with it.
    /// </remarks>
    public static IReadOnlyList<FeedQuote> Parse(string payload)
    {
        if (string.IsNullOrWhiteSpace(payload))
            return [];

        List<RawQuote> raw;

        try
        {
            raw = ReadQuotes(payload);
        }
        catch (JsonException)
        {
            return [];
        }

        var bySymbol = new Dictionary<string, RawQuote>(StringComparer.OrdinalIgnoreCase);

        // Last write wins: a payload carrying both a primary and a mirrored symbol for the same pair
        // should settle on one, and the later row is the fresher of the two.
        foreach (var quote in raw)
            bySymbol[quote.Symbol] = quote;

        var mapped = new List<FeedQuote>();

        foreach (var (symbol, code) in AsQuoted)
        {
            if (Take(bySymbol, symbol) is { } quote)
                mapped.Add(new FeedQuote(code, quote.Bid, quote.Ask, quote.RateDate));
        }

        foreach (var (symbol, code) in PerOunce)
        {
            if (Take(bySymbol, symbol) is { } quote)
            {
                mapped.Add(
                    new FeedQuote(
                        code,
                        quote.Bid / GramsPerTroyOunce,
                        quote.Ask / GramsPerTroyOunce,
                        quote.RateDate
                    )
                );
            }
        }

        // XAG_EUR is not quoted anywhere in the feed. Derived from the two that are, because a missing
        // pair reads downstream as "silver unavailable" — a different answer, and the wrong one.
        if (Take(bySymbol, "GUMUSD") is { } silverUsd && Take(bySymbol, "EURUSD") is { } eurUsd)
        {
            mapped.Add(
                new FeedQuote(
                    CurrencyCode.XAG_EUR,
                    silverUsd.Bid / eurUsd.Bid,
                    silverUsd.Ask / eurUsd.Ask,
                    silverUsd.RateDate
                )
            );
        }

        return mapped;
    }

    /// <summary>
    /// The quote for a symbol, or null when it is absent or unusable.
    /// </summary>
    /// <remarks>
    /// A zero side is dropped rather than stored. The feed reports a symbol it has no data for as
    /// <c>0/0</c> with a year-0001 timestamp; a zero rate is not a cheap rate, it divides into
    /// infinity in every conversion downstream.
    /// </remarks>
    private static RawQuote? Take(Dictionary<string, RawQuote> bySymbol, string symbol) =>
        bySymbol.TryGetValue(symbol, out var quote) && quote.Bid > 0 && quote.Ask > 0 ? quote : null;

    /// <summary>
    /// Pulls the quote array out of the envelope.
    /// </summary>
    /// <remarks>
    /// Hand-read rather than deserialised into a DTO graph: the envelope nests
    /// <c>data.data[]</c> and carries a dozen fields per row that mean nothing here, and every one of
    /// them would be a property to keep in step with someone else's payload.
    /// </remarks>
    private static List<RawQuote> ReadQuotes(string payload)
    {
        using var document = JsonDocument.Parse(payload);

        if (
            !document.RootElement.TryGetProperty("data", out var envelope)
            || !envelope.TryGetProperty("data", out var rows)
            || rows.ValueKind != JsonValueKind.Array
        )
        {
            return [];
        }

        var quotes = new List<RawQuote>(rows.GetArrayLength());

        foreach (var row in rows.EnumerateArray())
        {
            if (
                row.ValueKind != JsonValueKind.Object
                || !row.TryGetProperty("symbol", out var symbol)
                || symbol.GetString() is not { } name
                || !row.TryGetProperty("bid", out var bid)
                || !row.TryGetProperty("ask", out var ask)
                || !bid.TryGetDecimal(out var bidValue)
                || !ask.TryGetDecimal(out var askValue)
            )
            {
                continue;
            }

            quotes.Add(new RawQuote(name, bidValue, askValue, ReadTimestamp(row)));
        }

        return quotes;
    }

    private static DateTimeOffset ReadTimestamp(JsonElement row) =>
        row.TryGetProperty("timestamp", out var timestamp)
        && timestamp.GetString() is { } text
        && DateTimeOffset.TryParse(
            text,
            CultureInfo.InvariantCulture,
            DateTimeStyles.AdjustToUniversal,
            out var parsed
        )
            ? parsed
            : DateTimeOffset.UnixEpoch;

    private sealed record RawQuote(string Symbol, decimal Bid, decimal Ask, DateTimeOffset RateDate);
}
