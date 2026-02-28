namespace KuyumSmart.Application.Subscriptions.Create;

public sealed class CreateSubscriptionCommandValidator : AbstractValidator<CreateSubscriptionCommand>
{
    public CreateSubscriptionCommandValidator(IValidationLocalizer localizer)
    {
        RuleFor(x => x.TenantId)
            .GreaterThan(0)
            .WithMessage(localizer["Validation.TenantId.Invalid"])
            .WithName(localizer["PropertyName.TenantId"]);

        RuleFor(x => x.Plan)
            .IsInEnum()
            .WithMessage(localizer["Validation.Subscription.Plan.Invalid"])
            .WithName(localizer["PropertyName.NewPlan"]);

        RuleFor(x => x.BillingCycle)
            .IsInEnum()
            .WithMessage(localizer["Validation.Subscription.BillingCycle.Invalid"])
            .WithName(localizer["PropertyName.NewBillingCycle"]);
    }
}
