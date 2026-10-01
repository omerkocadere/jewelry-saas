using KuyumSmart.Application.SubscriptionPlans.Common;

namespace KuyumSmart.Application.SubscriptionPlans.Create;

public sealed class CreateSubscriptionPlanCommandValidator : AbstractValidator<CreateSubscriptionPlanCommand>
{
    public CreateSubscriptionPlanCommandValidator(ILocalizer localizer) => this.ApplySubscriptionPlanRules(localizer);
}
