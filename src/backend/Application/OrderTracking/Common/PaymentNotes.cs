using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Application.OrderTracking.Common;

/// <summary>
/// The payment note is picked from the tenant's own list ("Hazır seçenekler"), never typed — one entry, so the order
/// list filters by it exactly. The order holds the entry's id; the forms still name it by its words, which are unique in
/// the list. A note the order already holds stays though the list has since retired it.
/// </summary>
internal static class PaymentNotes
{
    /// <summary>
    /// The entry a form names: its id, or none for a blank. A retired entry is taken only from the order that holds it
    /// (<paramref name="heldId"/>); a name the list does not hold is refused.
    /// </summary>
    public static async Task<Result<int?>> ResolveAsync(
        IApplicationDbContext context,
        ILocalizer localizer,
        string? note,
        int? heldId,
        CancellationToken cancellationToken
    )
    {
        if (OrderText.Clean(note, OrderChoice.NameMaxLength) is not { } picked)
            return Result.Success<int?>(null);

        var entry = await context
            .OrderPaymentNotes.AsNoTracking()
            .Where(n => n.Name == picked)
            .Select(n => new { n.Id, n.IsActive })
            .FirstOrDefaultAsync(cancellationToken);
        if (entry is not null && (entry.IsActive || entry.Id == heldId))
            return Result.Success<int?>(entry.Id);

        return Result.Failure<int?>(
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
