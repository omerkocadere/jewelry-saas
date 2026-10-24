using KuyumSmart.Application.OrderTracking.Common;

namespace KuyumSmart.Application.OrderTracking.Orders.UpdateTrackedOrder;

public sealed class UpdateTrackedOrderCommandValidator : AbstractValidator<UpdateTrackedOrderCommand>
{
    public UpdateTrackedOrderCommandValidator(ILocalizer localizer)
    {
        TrackedOrderFormRules.Apply(this, localizer);
        RuleFor(x => x.CustomerChange).IsInEnum().WithName(localizer["PropertyName.CustomerChange"]);
    }
}
