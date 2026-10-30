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

        // The day not to ship before is no earlier than the order.
        RuleFor(x => x.SpecialShipDate)
            .Must((form, day) => !(day < (form.OrderedAt ?? timeProvider.GetUtcNow()).TenantDay()))
            .WithMessage(localizer["Validation.OrderTracking.Day.BeforeOrder"])
            .WithName(localizer["PropertyName.SpecialShipDate"]);

        TrackedOrderFormRules.Apply(this, localizer);

        // A repair says what is to be done — "kilidi kırık" — in the order's note.
        RuleFor(x => x.Note).NotEmpty().WithName(localizer["PropertyName.Note"]).When(x => x.RepairOf is not null);
    }
}
