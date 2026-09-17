using System.Linq.Expressions;
using KuyumSmart.Domain.Valuables;
using KuyumSmart.Domain.Vaults;

namespace KuyumSmart.Application.Vaults.Common;

/// <summary>
/// "This one valuable", as the four columns a drawer stores it under.
/// </summary>
/// <remarks>
/// <para><b>Equality on all four, never a skipped clause.</b> A kind populates exactly one
/// discriminator — cash carries a currency, a coin an id, everything else a purity — so asking for
/// <c>Currency IS NULL</c> on a scrap row is asking for what is already true. Writing it out keeps the
/// predicate an exact match on the valuable, and lets the history's asset filter seek the index whose
/// key is those four columns in that order.</para>
///
/// <para><b>Never the <c>AssetKey</c> string.</b> The key is a switch over the columns, computable in
/// SQL only as a CASE chain nobody would keep in step with <see cref="ValuableRef"/>.</para>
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
}
