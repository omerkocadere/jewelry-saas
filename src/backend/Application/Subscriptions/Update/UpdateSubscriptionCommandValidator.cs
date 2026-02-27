namespace KuyumSmart.Application.Subscriptions.Update;

public sealed class UpdateSubscriptionCommandValidator : AbstractValidator<UpdateSubscriptionCommand>
{
    public UpdateSubscriptionCommandValidator(IValidationLocalizer localizer)
    {
        RuleFor(x => x.TenantId)
            .GreaterThan(0)
            .WithMessage(_ => localizer["Validation.TenantId.Invalid"])
            .WithName(_ => localizer["PropertyName.TenantId"]);

        RuleFor(x => x.NewPlan)
            .IsInEnum()
            .When(x => x.NewPlan != default)
            .WithMessage(_ => localizer["Validation.Subscription.Plan.Invalid"])
            .WithName(_ => localizer["PropertyName.NewPlan"]);

        RuleFor(x => x.NewBillingCycle)
            .IsInEnum()
            .When(x => x.NewBillingCycle != default)
            .WithMessage(_ => localizer["Validation.Subscription.BillingCycle.Invalid"])
            .WithName(_ => localizer["PropertyName.NewBillingCycle"]);
    }
}
