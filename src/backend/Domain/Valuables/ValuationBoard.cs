using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.ExchangeRates;
using KuyumSmart.Domain.Products;

namespace KuyumSmart.Domain.Valuables;

/// <summary>The price of one gram of fine metal, where the figure came from and when it was read.</summary>
/// <param name="Price">Gram rate in the currency this entry is filed under. Always above zero.</param>
/// <param name="Source">
/// Feed or counter. Silver is always <see cref="PureGoldRateSource.Feed"/> — the counter can type a
/// has altın rate while the feed is silent and has no way to type a silver one, so a silver fiş
/// completed during an outage reports no profit rather than one somebody guessed.
/// </param>
/// <param name="AsOf">
/// When the quote was read, or <c>null</c> for a figure somebody typed. The Kasa screen prints it
/// beside the rate so a jeweler can see how old the number their drawer is measured by is.
/// </param>
public sealed record FineRate(decimal Price, PureGoldRateSource Source, DateTimeOffset? AsOf);

/// <summary>
/// Everything a fiş needs in order to say what its legs are worth in has — the day's rates and the
/// shop's own multipliers, read once and then answered from.
/// </summary>
/// <remarks>
/// <para><b>A snapshot, not a service.</b> Every leg of one document has to be measured against the
/// same instant: a ring priced off one reading and the scrap paid for it off the next reports a
/// profit the counter never made. The board is loaded once per request by
/// <c>Application/Valuables/Common/Valuer.cs</c> and handed to pure arithmetic, which is what lets
/// the arithmetic be pinned by tests that need no database and no feed.</para>
///
/// <para><b>The two fallbacks live here rather than at each call site.</b> "No tenant row means the
/// hallmark" and "no tenant row means the catalog figure" are the rules that make an unconfigured
/// shop trade at exactly what the metal is — earning nothing and losing nothing — and a copy of
/// either beside a caller is a chance for one caller to invent a margin the jeweler never set.</para>
/// </remarks>
public sealed record ValuationBoard
{
    /// <summary>Has altın gram rates, by the currency they are quoted in.</summary>
    public required IReadOnlyDictionary<DisplayCurrency, FineRate> GoldRates { get; init; }

    /// <summary>Has gümüş gram rates, by the currency they are quoted in.</summary>
    public required IReadOnlyDictionary<DisplayCurrency, FineRate> SilverRates { get; init; }

    /// <summary>
    /// The has milyem the shop counts a gram of scrap at, by hallmark. A hallmark with no entry
    /// counts at the hallmark itself — see <see cref="ScrapFinenessOf"/>.
    /// </summary>
    public required IReadOnlyDictionary<Karat, decimal> ScrapPureFineness { get; init; }

    /// <summary>
    /// Has grams one piece of each minted coin counts for, by coin id — the shop's has çarpanı, or
    /// the catalog convention where it has set none.
    /// </summary>
    public required IReadOnlyDictionary<int, decimal> CoinPureGold { get; init; }

    /// <summary>The gram rate <paramref name="metal"/> is quoted at in <paramref name="currency"/>, if any.</summary>
    public FineRate? RateFor(FineMetal metal, DisplayCurrency currency) =>
        (metal == FineMetal.Gold ? GoldRates : SilverRates).GetValueOrDefault(currency);

    /// <summary>
    /// The fineness a gram of scrap at <paramref name="purity"/> counts for.
    /// </summary>
    /// <remarks>
    /// Falls back to the hallmark, which is what makes a shop that has configured nothing earn
    /// exactly nothing on a purchase: paid, charged and counted all coincide. Inventing a default
    /// spread would book a margin the jeweler never agreed to.
    /// </remarks>
    public decimal ScrapFinenessOf(Karat purity) =>
        ScrapPureFineness.TryGetValue(purity, out var fineness) ? fineness : purity.GetFineness();

    /// <summary>
    /// Has grams one piece of coin <paramref name="goldCoinId"/> counts for, or <c>null</c> when the
    /// catalog does not carry it.
    /// </summary>
    /// <remarks>
    /// Null rather than zero for an unknown coin: the write path has already refused one, and a coin
    /// that reached a stored row before being retired must leave its fiş uncomputed rather than
    /// reported as having carried no gold.
    /// </remarks>
    public decimal? CoinPureGoldOf(int goldCoinId) =>
        CoinPureGold.TryGetValue(goldCoinId, out var grams) ? grams : null;
}
