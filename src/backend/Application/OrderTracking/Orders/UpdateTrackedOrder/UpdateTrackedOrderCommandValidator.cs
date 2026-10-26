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

        // A web order's total is typed, not summed: money, as every other figure of the form. None is no change.
        RuleFor(x => x.Total)
            .InclusiveBetween(0m, TrackedOrderFormRules.MaxMoney)
            .WithName(localizer["PropertyName.Amount"]);

        TrackedOrderFormRules.Apply(this, localizer);
        RuleFor(x => x.CustomerChange).IsInEnum().WithName(localizer["PropertyName.CustomerChange"]);
    }
}
