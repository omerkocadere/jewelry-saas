using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Application.OrderTracking.Orders.CancelTrackedOrder;

public sealed class CancelTrackedOrderCommandValidator : AbstractValidator<CancelTrackedOrderCommand>
{
    public CancelTrackedOrderCommandValidator(ILocalizer localizer)
    {
        RuleFor(x => x.Reason)
            .NotEmpty()
            .MaximumLength(TrackedOrder.CancelReasonMaxLength)
            .WithName(localizer["PropertyName.CancelReason"]);

        RuleFor(x => x.Note)
            .MaximumLength(TrackedOrder.CancelNoteMaxLength)
            .WithName(localizer["PropertyName.CancelNote"]);
    }
}
