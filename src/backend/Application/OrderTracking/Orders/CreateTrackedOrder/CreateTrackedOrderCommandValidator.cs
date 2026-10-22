using KuyumSmart.Application.OrderTracking.Common;

namespace KuyumSmart.Application.OrderTracking.Orders.CreateTrackedOrder;

public sealed class CreateTrackedOrderCommandValidator : AbstractValidator<CreateTrackedOrderCommand>
{
    public CreateTrackedOrderCommandValidator(ILocalizer localizer, TimeProvider timeProvider)
    {
        RuleFor(x => x.Channel).IsInEnum().WithName(localizer["PropertyName.OrderChannel"]);

        // An order cannot have been placed tomorrow; a few minutes of clock between the phone and the server can.
        RuleFor(x => x.OrderedAt)
            .LessThanOrEqualTo(_ => timeProvider.GetUtcNow().AddMinutes(10))
            .WithName(localizer["PropertyName.OrderedAt"])
            .When(x => x.OrderedAt is not null);

        TrackedOrderFormRules.Apply(this, localizer);
    }
}
