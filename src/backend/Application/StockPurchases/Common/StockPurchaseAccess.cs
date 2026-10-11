using KuyumSmart.Application.Vaults.Common;
using KuyumSmart.Domain.StockPurchases;

namespace KuyumSmart.Application.StockPurchases.Common;

/// <summary>Which purchases a user may read and cancel.</summary>
/// <remarks>
/// <para>The endpoints admit the owner and the stock officer, and the tenant filter does not narrow to a
/// store: without this an officer bound to one branch reads what every branch paid its workshops. An
/// admin reaches every store; an officer the one they stand in — and one with no store, a stale cookie,
/// reaches none of those, because no purchase has a null store.</para>
///
/// <para><b>And every purchase into a drawer they work.</b> Recording is allowed by drawer
/// (<see cref="VaultAccess"/>), and an officer may be assigned a drawer in another branch. Read by store
/// alone, a purchase they recorded there answered "not found" the moment it was saved, and they could
/// neither see nor cancel it — so they recorded it again, and the grams and the debt doubled. The
/// drawer rule is <see cref="VaultAccess.Accessible"/>, captured and inlined as a subquery, not a
/// second copy of it.</para>
/// </remarks>
internal static class StockPurchaseAccess
{
    public static IQueryable<StockPurchase> Accessible(
        this IQueryable<StockPurchase> purchases,
        IApplicationDbContext context,
        ICurrentUser user
    )
    {
        if (user.IsAnyAdmin)
            return purchases;

        var worked = context.Vaults.OfAnyKind().Accessible(user).Select(v => v.Id);

        return purchases.Where(p => p.StoreId == user.StoreId || worked.Contains(p.VaultId));
    }
}
