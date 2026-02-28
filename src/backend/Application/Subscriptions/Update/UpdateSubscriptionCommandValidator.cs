namespace KuyumSmart.Application.Subscriptions.Update;

public sealed class UpdateSubscriptionCommandValidator : AbstractValidator<UpdateSubscriptionCommand>
{
    public UpdateSubscriptionCommandValidator(IValidationLocalizer localizer)
    {
        RuleFor(x => x.TenantId)
            .GreaterThan(0)
            .WithMessage(localizer["Validation.TenantId.Invalid"])
            .WithName(localizer["PropertyName.TenantId"]);

        RuleFor(x => x.NewPlan)
            .IsInEnum()
            .When(x => x.NewPlan != default)
            .WithMessage(localizer["Validation.Subscription.Plan.Invalid"])
            .WithName(localizer["PropertyName.NewPlan"]);

        RuleFor(x => x.NewBillingCycle)
            .IsInEnum()
            .When(x => x.NewBillingCycle != default)
            .WithMessage(localizer["Validation.Subscription.BillingCycle.Invalid"])
            .WithName(localizer["PropertyName.NewBillingCycle"]);
    }
}
