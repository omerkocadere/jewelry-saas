using KuyumSmart.Application.OrderTracking.Common;

namespace KuyumSmart.Application.OrderTracking.Orders.CreateTrackedOrder;

public sealed class CreateTrackedOrderCommandValidator : AbstractValidator<CreateTrackedOrderCommand>
{
    public CreateTrackedOrderCommandValidator(ILocalizer localizer, TimeProvider timeProvider)
    {
        // An order cannot have been placed tomorrow; a few minutes of clock between the phone and the server can.
        RuleFor(x => x.OrderedAt)
            .LessThanOrEqualTo(_ => timeProvider.GetUtcNow().AddMinutes(10))
            .WithName(localizer["PropertyName.OrderedAt"])
            .When(x => x.OrderedAt is not null);

        TrackedOrderFormRules.Apply(this, localizer);

        // A repair says what is to be done — "kilidi kırık" — in the order's note.
        RuleFor(x => x.Note).NotEmpty().WithName(localizer["PropertyName.Note"]).When(x => x.RepairOf is not null);
    }
}
