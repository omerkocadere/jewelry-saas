using KuyumSmart.Application.SubscriptionPlans.Common;

namespace KuyumSmart.Application.SubscriptionPlans.Update;

public sealed class UpdateSubscriptionPlanCommandValidator : AbstractValidator<UpdateSubscriptionPlanCommand>
{
    public UpdateSubscriptionPlanCommandValidator(ILocalizer localizer)
    {
        RuleFor(x => x.Id).GreaterThan(0);

        this.ApplySubscriptionPlanRules(localizer);
    }
}
