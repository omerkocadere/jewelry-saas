using KuyumSmart.Application.OrderTracking.Common;

namespace KuyumSmart.Application.OrderTracking.Setup.SetOrderChoices;

/// <summary>
/// The shop's ready-made choices for the order forms — platings, payment notes, order notes — each list whole, as the
/// owner left it. A choice is a shortcut, never a rule: the forms still take any text.
/// </summary>
public sealed record SetOrderChoicesCommand : ICommand, ITenantScoped
{
    public IReadOnlyList<string> PlatingChoices { get; init; } = [];
    public IReadOnlyList<string> PaymentNoteChoices { get; init; } = [];
    public IReadOnlyList<string> OrderNoteChoices { get; init; } = [];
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
        settings.SetChoices(request.PlatingChoices, request.PaymentNoteChoices, request.OrderNoteChoices);
        await context.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}
