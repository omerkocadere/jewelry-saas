using KuyumSmart.Application.OrderTracking.Common;
using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Application.OrderTracking.Setup.SetOrderChoices;

/// <summary>
/// The shop's ready-made choices for the order forms — platings, payment notes, order notes — each list whole, as the
/// owner left it, and the duplicate window beside them. A choice is a shortcut, never a rule: the forms still take any text.
/// </summary>
public sealed record SetOrderChoicesCommand : ICommand, ITenantScoped
{
    public IReadOnlyList<string> PlatingChoices { get; init; } = [];
    public IReadOnlyList<string> PaymentNoteChoices { get; init; } = [];
    public IReadOnlyList<string> OrderNoteChoices { get; init; } = [];

    /// <summary>How many days apart two orders of one customer can be and still be offered as a possible duplicate.</summary>
    public int DuplicateWindowDays { get; init; } = OrderTrackingSettings.DefaultDuplicateWindowDays;
}

internal sealed class SetOrderChoicesCommandHandler(
    IApplicationDbContext context,
    ICurrentUser currentUser,
    TimeProvider timeProvider
) : ICommandHandler<SetOrderChoicesCommand>
{
    public async Task<Result> Handle(SetOrderChoicesCommand request, CancellationToken cancellationToken)
    {
        var settings = await OrderTrackingSettingsStore.GetOrCreateAsync(
            context,
            currentUser.TenantId!.Value,
            timeProvider.GetUtcNow(),
            cancellationToken
        );
        settings.SetChoices(
            request.PlatingChoices,
            request.PaymentNoteChoices,
            request.OrderNoteChoices,
            request.DuplicateWindowDays
        );
        await context.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}
