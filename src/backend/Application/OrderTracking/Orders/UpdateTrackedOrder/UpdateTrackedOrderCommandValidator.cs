using KuyumSmart.Application.OrderTracking.Common;

namespace KuyumSmart.Application.OrderTracking.Orders.UpdateTrackedOrder;

public sealed class UpdateTrackedOrderCommandValidator : AbstractValidator<UpdateTrackedOrderCommand>
{
    public UpdateTrackedOrderCommandValidator(ILocalizer localizer, TimeProvider timeProvider)
    {
        // As on a new order: never a day to come; a few minutes of clock between the phone and the server can.
        RuleFor(x => x.OrderedAt)
            .LessThanOrEqualTo(_ => timeProvider.GetUtcNow().AddMinutes(10))
            .WithName(localizer["PropertyName.OrderedAt"])
            .When(x => x.OrderedAt is not null);

        TrackedOrderFormRules.Apply(this, localizer);
        RuleFor(x => x.CustomerChange).IsInEnum().WithName(localizer["PropertyName.CustomerChange"]);
    }
}
