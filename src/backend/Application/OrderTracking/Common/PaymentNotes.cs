namespace KuyumSmart.Application.OrderTracking.Common;

/// <summary>
/// The payment note is picked from the tenant's own list ("Hazır seçenekler"), never typed — one value, so the order
/// list filters by it exactly. A note the order already holds stays though the list has since dropped or renamed it.
/// </summary>
internal static class PaymentNotes
{
    public static async Task<Result> CheckAsync(
        IApplicationDbContext context,
        ILocalizer localizer,
        string? note,
        string? held,
        CancellationToken cancellationToken
    )
    {
        var picked = note?.Trim();
        if (string.IsNullOrEmpty(picked) || picked == held)
            return Result.Success();

        var settings = await context.OrderTrackingSettings.AsNoTracking().FirstOrDefaultAsync(cancellationToken);
        if (settings?.PaymentNoteChoices.Contains(picked) == true)
            return Result.Success();

        return Result.Failure(
            Error.FieldValidation(
                new Dictionary<string, string[]>
                {
                    [nameof(ITrackedOrderForm.PaymentNote)] =
                    [
                        localizer["Validation.OrderTracking.PaymentNote.NotListed"],
                    ],
                }
            )
        );
    }
}
