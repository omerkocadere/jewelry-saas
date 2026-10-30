using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Application.Common.Interfaces.Services;

/// <summary>
/// Prices a valuable at the counter: fetches the live metal rate, applies the tenant's own buying or
/// selling rate, and reports both the money and the fine metal involved.
/// </summary>
/// <remarks>
/// <para>The thin adapter over <see cref="ValuationMath"/> — it resolves the three inputs the maths
/// cannot know (the live gram rate, the tenant's scrap fineness, the tenant's coin premium) and does
/// no arithmetic of its own.</para>
///
/// <para><b>What comes back is a suggestion, not a verdict.</b> A jeweler negotiates — "sana doları
/// 41'den alayım" — so the price this returns pre-fills a field the operator can overwrite. When no
/// quote exists at all (sterling and Canadian dollars have no rate pair), the result carries
/// <see cref="ValuationResult.RateUsed"/> as <c>null</c> and a zero price, which is the signal that
/// the operator has to type one. That is deliberately not an error: refusing the tender would be
/// wrong, and quoting sterling as if it were lira would be worse.</para>
/// </remarks>
public interface IValuationService
{
    /// <summary>
    /// Values <paramref name="quantity"/> of <paramref name="asset"/> on the given
    /// <paramref name="side"/>, expressed in <paramref name="currency"/>.
    /// </summary>
    /// <remarks>
    /// <paramref name="quantity"/> is always positive — grams, a count of coins, or a face amount of
    /// cash. Direction is carried by <paramref name="side"/> and by the ledger entry that records the
    /// result, never by the sign.
    /// </remarks>
    Task<Result<ValuationResult>> ValueAsync(
        ValuableRef asset,
        decimal quantity,
        ValuationSide side,
        DisplayCurrency currency,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// The tenant's price for one gram of has altın on the given <paramref name="side"/>: its own has milyem ×
    /// the live has rate — the has line of its price boards.
    /// </summary>
    /// <returns><c>null</c> when the feed has no has rate to quote — never a zero.</returns>
    /// <remarks>
    /// Beside <see cref="ValueAsync"/> rather than through it: has is the rate every valuable is priced
    /// off, not a valuable the counter holds, so it has no <see cref="ValuableRef"/> to be asked by.
    /// </remarks>
    Task<decimal?> QuotePureGoldAsync(
        ValuationSide side,
        DisplayCurrency currency,
        CancellationToken cancellationToken = default
    );
}
