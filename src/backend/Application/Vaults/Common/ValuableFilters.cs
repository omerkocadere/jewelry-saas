using System.Linq.Expressions;
using KuyumSmart.Domain.Valuables;
using KuyumSmart.Domain.Vaults;

namespace KuyumSmart.Application.Vaults.Common;

/// <summary>
/// "This one valuable", as the four columns a drawer stores it under.
/// </summary>
/// <remarks>
/// <para><b>One spelling, because three readers have to agree on it exactly.</b> A drawer's history
/// page, the balance the running column counts back from, and the sum of everything newer than that
/// page are three queries that must cover the same rows — if the page selects rows the sum does not,
/// the balance walks off by whatever fell through the gap and the column silently lies about a figure
/// the whole screen exists to explain. They were three hand-written predicates, and one of them
/// spelled the null columns differently from the other two.</para>
///
/// <para><b>Equality on all four, never a skipped clause.</b> A kind populates exactly one
/// discriminator — cash carries a currency, a coin an id, everything else a purity — so asking for
/// <c>Currency IS NULL</c> on a scrap row is asking for what is already true. Writing it out is what
/// makes the three predicates provably the same rather than accidentally the same.</para>
/// </remarks>
internal static class ValuableFilters
{
    /// <param name="asset">
    /// <c>null</c> asks for every valuable — the unfiltered history. The predicate returned then
    /// matches everything, so a caller may apply it unconditionally or skip it; both read the same.
    /// </param>
    public static Expression<Func<VaultMovement, bool>> Movement(ValuableRef? asset) =>
        asset is null
            ? _ => true
            : m =>
                m.Kind == asset.Kind
                && m.Currency == asset.Currency
                && m.Purity == asset.Purity
                && m.GoldCoinId == asset.GoldCoinId;

    /// <inheritdoc cref="Movement"/>
    public static Expression<Func<VaultBalance, bool>> Balance(ValuableRef asset) =>
        b =>
            b.Kind == asset.Kind
            && b.Currency == asset.Currency
            && b.Purity == asset.Purity
            && b.GoldCoinId == asset.GoldCoinId;
}
