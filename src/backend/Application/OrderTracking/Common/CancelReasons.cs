using KuyumSmart.Application.OrderTracking.Orders.CancelTrackedOrder;
using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Application.OrderTracking.Common;

/// <summary>
/// A cancel's reason is picked from the tenant's own list ("Hazır seçenekler"), never typed — one entry, so the order list
/// filters by it and the report counts it exactly. What the tenant wants to add goes in the note.
/// </summary>
internal static class CancelReasons
{
    /// <summary>The entry the dialog names, in use; a name the list does not hold, or one retired, is refused.</summary>
    public static async Task<Result<OrderCancelReason>> ResolveAsync(
        IApplicationDbContext context,
        ILocalizer localizer,
        string reason,
        CancellationToken cancellationToken
    )
    {
        // A tenant that never opened the settings has no reasons yet: it starts with the defaults.
        await OrderChoiceStore.EnsureCancelReasonsAsync(context, cancellationToken);

        var picked = OrderText.Clean(reason, OrderChoice.NameMaxLength);
        var entry = picked is null
            ? null
            : await context.OrderCancelReasons.FirstOrDefaultAsync(
                r => r.Name == picked && r.IsActive,
                cancellationToken
            );
        if (entry is not null)
            return entry;

        return Result.Failure<OrderCancelReason>(
            Error.FieldValidation(
                new Dictionary<string, string[]>
                {
                    [nameof(CancelTrackedOrderCommand.Reason)] =
                    [
                        localizer["Validation.OrderTracking.CancelReason.NotListed"],
                    ],
                }
            )
        );
    }
}
