using KuyumSmart.Application.OrderTracking.Orders.CancelTrackedOrder;
using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Application.OrderTracking.Common;

/// <summary>
/// A cancel's reason is picked from the tenant's own list ("Hazır seçenekler"), never typed — one value, so the order list
/// filters by it and the report counts it exactly. What the tenant wants to add goes in the note.
/// </summary>
internal static class CancelReasons
{
    public static async Task<Result> CheckAsync(
        IApplicationDbContext context,
        ILocalizer localizer,
        string reason,
        DateTimeOffset now,
        CancellationToken cancellationToken
    )
    {
        // A tenant that never opened the settings has no row yet: the one made here starts with the default list.
        var settings = await OrderTrackingSettingsStore.GetOrCreateAsync(context, now, cancellationToken);
        if (settings.CancelReasonChoices.Contains(reason.Trim(), StringComparer.Ordinal))
            return Result.Success();

        return Result.Failure(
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
