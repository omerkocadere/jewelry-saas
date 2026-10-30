using KuyumSmart.Application.OrderTracking.Common;
using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Application.OrderTracking.Setup.SetOrderChoices;

/// <summary>
/// The tenant's ready-made choices for the order forms — platings, payment notes, order notes, cancel reasons — each
/// list whole, as the owner left it, and the duplicate window beside them. Payment notes, and platings for a product
/// the web tenant sells in none, are rules: a new value must be on the list, though one an order already holds stays
/// when the list drops it (<see cref="PaymentNotes"/>, <see cref="TrackedOrderLineDrafts"/>). Order notes and cancel
/// reasons are shortcuts: the box takes any text.
/// </summary>
public sealed record SetOrderChoicesCommand : ICommand, ITenantScoped
{
    public IReadOnlyList<string> PlatingChoices { get; init; } = [];
    public IReadOnlyList<string> PaymentNoteChoices { get; init; } = [];
    public IReadOnlyList<string> OrderNoteChoices { get; init; } = [];
    public IReadOnlyList<string> CancelReasonChoices { get; init; } = [];

    /// <summary>How many days apart two orders of one customer can be and still be offered as a possible duplicate.</summary>
    public int DuplicateWindowDays { get; init; } = OrderTrackingSettings.DefaultDuplicateWindowDays;
}

internal sealed class SetOrderChoicesCommandHandler(IApplicationDbContext context, TimeProvider timeProvider)
    : ICommandHandler<SetOrderChoicesCommand>
{
    public async Task<Result> Handle(SetOrderChoicesCommand request, CancellationToken cancellationToken)
    {
        var settings = await OrderTrackingSettingsStore.GetOrCreateAsync(
            context,
            timeProvider.GetUtcNow(),
            cancellationToken
        );
        settings.SetChoices(
            request.PlatingChoices,
            request.PaymentNoteChoices,
            request.OrderNoteChoices,
            request.CancelReasonChoices,
            request.DuplicateWindowDays
        );
        await context.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}
