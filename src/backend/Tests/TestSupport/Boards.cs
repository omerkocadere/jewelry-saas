using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Tests.TestSupport;

/// <summary>
/// A tenant's hasa dönüşüm çarpanları, resolved the way <c>Valuer</c> resolves them.
/// </summary>
/// <remarks>
/// <para><b>Through <see cref="ValuationRates.FineConversions"/> rather than listed by hand</b>, so a
/// test board carries exactly what a request's board carries: the tenant's figures where it set them, the
/// hallmark and the catalog convention everywhere else. Hand-listed boards silently left out every
/// valuable the test did not mention, and a screen that reads one of those reports it unvalued —
/// a failure about the fixture, not about the code under test.</para>
///
/// <para><c>FineValuationTests</c> deliberately does not use this: its subject <i>is</i> the board's
/// contract, including what an absent valuable means, so it states its table outright.</para>
/// </remarks>
internal static class Boards
{
    /// <summary>
    /// The conversions table, with the tenant's own figures laid over the conventions.
    /// </summary>
    /// <param name="scrap">Has milyem per hallmark of hurda. Hallmarks left out count at their own mark.</param>
    /// <param name="bars">Has milyem per hallmark of bullion. Hallmarks left out count at their own mark.</param>
    /// <param name="coins">
    /// Has grams per piece, by coin id — the catalog as this tenant reads it. A coin left out is one the
    /// catalog does not carry, and comes back unvalued.
    /// </param>
    public static IReadOnlyDictionary<ValuableRef, decimal> Conversions(
        IReadOnlyDictionary<Karat, decimal>? scrap = null,
        IReadOnlyDictionary<Karat, decimal>? bars = null,
        IReadOnlyDictionary<int, decimal>? coins = null
    ) =>
        ValuationRates.FineConversions(
            scrap?.ToDictionary(e => e.Key, e => new TenantGoldRate { Purity = e.Key, PureFineness = e.Value }) ?? [],
            bars?.ToDictionary(e => e.Key, e => new TenantSilverBarRate { Purity = e.Key, PureFineness = e.Value })
                ?? [],
            coins?.ToDictionary(e => e.Key, e => new GoldCoin { Id = e.Key, PureGoldGrams = e.Value }) ?? [],
            // Empty, because the figures above are already the ones this tenant counts by: a çarpan and
            // the catalog entry it overrides produce one number, and a test that named both would be
            // asserting which of two identical answers came back.
            coinRates: new Dictionary<int, TenantCoinRate>()
        );
}
