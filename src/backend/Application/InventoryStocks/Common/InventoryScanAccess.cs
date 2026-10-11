using KuyumSmart.Domain.InventoryStocks;

namespace KuyumSmart.Application.InventoryStocks.Common;

/// <summary>Which inventory scans a user may read and open.</summary>
/// <remarks>
/// The endpoints admit the owner and the stock officer, and the tenant filter does not narrow to a
/// store: without this an officer bound to one branch lists every branch's counts and reads another
/// store's codes, weights and missing pieces off any scan id. An admin reaches every store; an officer
/// the one they stand in — and one with no store, a stale cookie, reaches none, because no scan has a
/// null store. A request's own store filter may narrow this further, never widen it.
/// </remarks>
internal static class InventoryScanAccess
{
    public static IQueryable<InventoryStock> Accessible(this IQueryable<InventoryStock> scans, ICurrentUser user) =>
        user.IsAnyAdmin ? scans : scans.Where(s => s.StoreId == user.StoreId);

    /// <summary>Whether this user may open a count in <paramref name="storeId"/>: an admin anywhere, an officer at home.</summary>
    public static bool MayCount(this ICurrentUser user, int storeId) => user.IsAnyAdmin || user.StoreId == storeId;
}
