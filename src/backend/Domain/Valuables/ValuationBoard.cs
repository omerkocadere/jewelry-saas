using KuyumSmart.Domain.ExchangeRates;

namespace KuyumSmart.Domain.Valuables;

/// <summary>The price of one gram of fine metal, where the figure came from and when it was read.</summary>
/// <param name="Price">Gram rate in the currency this entry is filed under. Always above zero.</param>
/// <param name="Source">
/// The feed, or in its silence the counter — and, on a board the tenant's holdings are counted on, the
/// tenant's own has fiyatı over both. See <see cref="PureGoldRateSource"/>.
/// </param>
/// <param name="AsOf">
/// When the figure was read or set, or <c>null</c> when nothing dates it. The Kasa screen prints it
/// beside the rate so a jeweler can see how old the number their drawer is measured by is.
/// </param>
public sealed record FineRate(decimal Price, PureGoldRateSource Source, DateTimeOffset? AsOf);

/// <summary>
/// Everything a fiş needs in order to say what its legs are worth in has — the day's rates and the
/// tenant's own hasa dönüşüm çarpanları, read once and then answered from.
/// </summary>
/// <remarks>
/// <para><b>A snapshot, not a service.</b> Every leg of one document has to be measured against the
/// same instant: a ring priced off one reading and the scrap paid for it off the next reports a
/// profit the counter never made. The board is loaded once per request by
/// <c>Application/Valuables/Common/Valuer.cs</c> and handed to pure arithmetic, which is what lets
/// the arithmetic be pinned by tests that need no database and no feed.</para>
///
/// <para><b>Resolved, not raw.</b> Every fallback — "no row for this hallmark means the hallmark
/// itself", "no row for this coin means the catalog figure" — is spent while the board is built, in
/// <see cref="ValuationRates.FineConversions"/>. What arrives here is the tenant's final answer for
/// each valuable, so the arithmetic below reads one table and decides nothing.</para>
/// </remarks>
public sealed record ValuationBoard
{
    /// <summary>Has altın gram rates, by the currency they are quoted in.</summary>
    public required IReadOnlyDictionary<DisplayCurrency, FineRate> GoldRates { get; init; }

    /// <summary>Has gümüş gram rates, by the currency they are quoted in.</summary>
    public required IReadOnlyDictionary<DisplayCurrency, FineRate> SilverRates { get; init; }

    /// <summary>
    /// The tenant's hasa dönüşüm çarpanı for every countable valuable: has grams one unit of it counts
    /// for.
    /// </summary>
    /// <remarks>
    /// <para><b>One table for what used to be three rules.</b> A çeyrek counts at adet × 1,605, a gram
    /// of 22K hurda at gram × 0,900, a gram altın at gram × its own çarpan — three sentences that are
    /// one multiplication with three sources for the multiplier. Keyed by the valuable itself, the
    /// sources collapse and <see cref="FineValuation.Of"/> is left with the multiplication.</para>
    ///
    /// <para><b>Cash is deliberately absent.</b> Money carries no has of its own; what a banknote is
    /// worth is a <i>price</i> that moves every minute, and it is answered by <see cref="GoldRates"/>
    /// and <see cref="SilverRates"/>. Filing the two under one name would put a convention that holds
    /// for years beside a quote that holds for minutes.</para>
    /// </remarks>
    public required IReadOnlyDictionary<ValuableRef, decimal> FineConversions { get; init; }

    /// <summary>The gram rate <paramref name="metal"/> is quoted at in <paramref name="currency"/>, if any.</summary>
    public FineRate? RateFor(FineMetal metal, DisplayCurrency currency) =>
        (metal == FineMetal.Gold ? GoldRates : SilverRates).GetValueOrDefault(currency);

    /// <summary>
    /// Has grams one unit of <paramref name="asset"/> counts for, or <c>null</c> when the tenant's board
    /// has no answer for it.
    /// </summary>
    /// <remarks>
    /// <b>Null rather than zero, and that is the whole reason this returns a nullable.</b> A valuable
    /// absent from the table is one the board cannot speak for — a coin the catalog has retired, a
    /// hallmark no longer traded — and a leg valued at nought would report the fiş as having carried no
    /// metal instead of leaving it uncomputed. The write path has already refused an unknown valuable;
    /// this is for the stored row that predates its retirement.
    /// </remarks>
    public decimal? FineGramsPerUnitOf(ValuableRef asset) =>
        FineConversions.TryGetValue(asset, out var grams) ? grams : null;
}
