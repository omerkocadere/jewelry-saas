using KuyumSmart.Domain.StockPurchases;

namespace KuyumSmart.Application.StockPurchases.Common;

/// <summary>Which purchases a user may read.</summary>
/// <remarks>
/// The endpoints admit the owner and the stock officer, and the tenant filter does not narrow to a
/// store: without this an officer bound to one branch reads what every branch paid its workshops. An
/// admin reaches every store; an officer the one they stand in — and one with no store, a stale
/// cookie, reaches none, because no purchase has a null store.
/// </remarks>
internal static class StockPurchaseAccess
{
    public static IQueryable<StockPurchase> Accessible(this IQueryable<StockPurchase> purchases, ICurrentUser user) =>
        user.IsAnyAdmin ? purchases : purchases.Where(p => p.StoreId == user.StoreId);
}
