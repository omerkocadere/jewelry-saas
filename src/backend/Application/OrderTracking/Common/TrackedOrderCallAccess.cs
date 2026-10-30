using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Application.OrderTracking.Common;

internal static class TrackedOrderCallAccess
{
    /// <summary>
    /// Who may take a logged call out: the one who logged it, or the tenant's owner — not another member of the staff.
    /// The drawer's delete button and the command ask this same question, so the button is never offered to one the
    /// server would refuse.
    /// </summary>
    public static bool MayDelete(this ICurrentUser user, TrackedOrderCall call) =>
        user.IsTenantAdmin || (user.UserId is { } id && call.CreatedBy == id);
}
