using System.Globalization;
using System.Text.Json;
using KuyumSmart.Domain.ExchangeRates;

namespace KuyumSmart.Infrastructure.Services.ExchangeRates;

/// <summary>One quote lifted out of a price feed, in the units this system stores.</summary>
/// <param name="RateDate">When the market moved, as the feed reports it — not when we looked.</param>
/// <param name="SourceSymbol">
/// The provider's own name for the instrument this was read from — <c>ALTIN</c>, <c>GUMTRY</c>,
/// <c>TEK_ESKI</c>, or the pair a derived cross came out of.
/// </param>
/// <remarks>
/// <b><see cref="SourceSymbol"/> is carried, not dropped.</b> It is what
/// <see cref="ExchangeRate.SourceSymbol"/> exists to store, and the mapping from a feed symbol to a
/// currency code is the one part of this pipeline no query can show: a rate arriving from the wrong
/// symbol looks exactly like a rate arriving from the right one. The column was added after prod
/// carried silver from a source that had stopped publishing a day earlier — and then went on being
/// written NULL by the only writer there is, because the symbol died here in <c>Parse</c>.
/// </remarks>
public sealed record FeedQuote(
    CurrencyCode CurrencyCode,
    decimal Bid,
    decimal Ask,
    DateTimeOffset RateDate,
    string SourceSymbol
);

/// <summary>
/// Translates a Harem Altın price payload into <see cref="ExchangeRate"/> quotes.
/// </summary>
/// <remarks>
/// <para><b>The feed mixes units, and the answer is to pick the symbol that needs no arithmetic.</b>
/// The payload carries the same gold three ways: per gram (<c>ALTIN</c>, <c>USDPURE</c>,
/// <c>PAREUR</c>), per kilogram (<c>EURKG</c>) and per troy ounce (<c>XAUUSD</c>, <c>XAUEUR</c>).
/// <see cref="ExchangeRate.BuyingPrice"/> is read straight back as a gram rate, so an unconverted
/// ounce misprices every product by a factor of 31 and still looks like a price. Rather than divide,
/// this maps only the per-gram symbols — a conversion that is never written cannot be written
/// wrongly.</para>
///
/// <para>Silver follows the same rule for a sharper reason: the feed's <c>XAGUSD</c> ounce price does
/// not reconcile with its own <c>GUMTRY ÷ USDTRY</c>, while the gram quote <c>GUMUSD</c> does. Those
/// two are not the same silver, so converting the ounce would have produced a defensible-looking
/// number that was simply wrong.</para>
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
    /// <para><b><c>AYAR22</c>, <c>AYAR14</c> are their own retail tier, not scrap.</b> They quote
    /// finished 22K and 14K gram gold and go straight to <see cref="CurrencyCode.AYAR_22"/> /
    /// <see cref="CurrencyCode.AYAR_14"/> with no fineness multiplier — a third and fourth
    /// gram-gold tier alongside 24K <see cref="CurrencyCode.GRAM_ALTIN"/>. What a shop pays for
    /// <i>scrap</i> is a separate question and still stays the counter's own milyem, on its valuation
    /// settings; the provider quotes no scrap price at all.</para>
    ///
    /// <para><b>Has and bullion are two symbols, not one.</b> <c>ALTIN</c> is the metal — the reference
    /// scrap is valued against. <c>KULCEALTIN</c> is a stamped bar, a manufactured product the provider
    /// files under <c>SARRAFIYE</c> with the coins, quoted a little under has on the bid and over it on
    /// the ask. Reading a bar off <c>ALTIN</c> loses the shop about 27 lira a gram on each side.</para>
    /// </remarks>
    private static readonly Dictionary<string, CurrencyCode> AsQuoted = new(StringComparer.OrdinalIgnoreCase)
    {
        // Gold per gram, three currencies, three unrelated provider names. All three are already per
        // gram — no ounce or kilo arithmetic anywhere in this table, which is the point of choosing
        // these symbols over XAUUSD/XAUEUR (ounces) or EURKG (kilos).
        ["ALTIN"] = CurrencyCode.HAS_ALTIN, // "has fiyatı" — TRY per gram of fine gold
        ["USDPURE"] = CurrencyCode.HAS_USD,
        ["PAREUR"] = CurrencyCode.HAS_EUR,
        ["KULCEALTIN"] = CurrencyCode.GRAM_ALTIN, // stamped bar (24 ayar), lira per gram
        ["AYAR22"] = CurrencyCode.AYAR_22, // finished 22K jewelry, quoted directly — no multiplier
        ["AYAR14"] = CurrencyCode.AYAR_14, // finished 14K jewelry, quoted directly — no multiplier
        ["GUMTRY"] = CurrencyCode.GUMUS_TL,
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
        ["ATA5_ESKI"] = CurrencyCode.ATA5_ESKI,
        ["ATA5_YENI"] = CurrencyCode.ATA5_YENI,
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
                mapped.Add(new FeedQuote(code, quote.Bid, quote.Ask, quote.RateDate, symbol));
        }

        // XAG_EUR is not quoted anywhere in the feed. Derived from the two that are, because a missing
        // pair reads downstream as "silver unavailable" — a different answer, and the wrong one.
        //
        // Each side crosses against the OPPOSITE side of EURUSD, which is what makes the derived
        // quote realisable. Taking the euro bid means selling silver at its bid and buying euros at
        // the euro ask; the ask is the mirror. Dividing bid by bid and ask by ask — which this did —
        // narrows the spread from both ends by roughly the EURUSD spread, so the shop's bid sits
        // above and its ask below what the market would actually give, and it loses on every gram in
        // both directions. Worked: silver 1,20/1,25 against EURUSD 1,08/1,10 is 1,0909/1,1574, not
        // the 1,1111/1,1364 the paired division produced.
        if (Take(bySymbol, "GUMUSD") is { } silverUsd && Take(bySymbol, "EURUSD") is { } eurUsd)
        {
            mapped.Add(
                new FeedQuote(
                    CurrencyCode.XAG_EUR,
                    silverUsd.Bid / eurUsd.Ask,
                    silverUsd.Ask / eurUsd.Bid,
                    // The older of the two legs: a cross is only as current as its stalest half, and
                    // stamping it with the fresher one hides a leg that has stopped moving behind a
                    // timestamp that has not.
                    silverUsd.RateDate < eurUsd.RateDate ? silverUsd.RateDate : eurUsd.RateDate,
                    "GUMUSD/EURUSD"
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
