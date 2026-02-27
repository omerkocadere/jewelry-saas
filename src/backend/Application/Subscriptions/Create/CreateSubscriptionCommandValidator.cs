namespace KuyumSmart.Application.Subscriptions.Create;

public sealed class CreateSubscriptionCommandValidator : AbstractValidator<CreateSubscriptionCommand>
{
    public CreateSubscriptionCommandValidator(IValidationLocalizer localizer)
    {
        RuleFor(x => x.TenantId)
            .GreaterThan(0)
            .WithMessage(_ => localizer["Validation.TenantId.Invalid"])
            .WithName(_ => localizer["PropertyName.TenantId"]);

        RuleFor(x => x.Plan)
            .IsInEnum()
            .WithMessage(_ => localizer["Validation.Subscription.Plan.Invalid"])
            .WithName(_ => localizer["PropertyName.NewPlan"]);

        RuleFor(x => x.BillingCycle)
            .IsInEnum()
            .WithMessage(_ => localizer["Validation.Subscription.BillingCycle.Invalid"])
            .WithName(_ => localizer["PropertyName.NewBillingCycle"]);
    }
}
