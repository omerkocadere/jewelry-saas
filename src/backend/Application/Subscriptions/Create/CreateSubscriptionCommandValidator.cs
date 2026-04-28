namespace KuyumSmart.Application.Subscriptions.Create;

public sealed class CreateSubscriptionCommandValidator : AbstractValidator<CreateSubscriptionCommand>
{
    public CreateSubscriptionCommandValidator(ILocalizer localizer)
    {
        RuleFor(x => x.TenantId)
            .GreaterThan(0)
            .WithMessage(localizer["Validation.TenantId.Invalid"])
            .WithName(localizer["PropertyName.TenantId"]);

        RuleFor(x => x.PlanId)
            .GreaterThan(0)
            .WithMessage(localizer["Validation.Subscription.Plan.Invalid"])
            .WithName(localizer["PropertyName.PlanId"]);

        RuleFor(x => x.BillingCycle)
            .IsInEnum()
            .WithMessage(localizer["Validation.Subscription.BillingCycle.Invalid"])
            .WithName(localizer["PropertyName.BillingCycle"]);

        RuleFor(x => x.SeatCount)
            .GreaterThan(0)
            .WithMessage(localizer["Validation.Subscription.SeatCount.Invalid"])
            .WithName(localizer["PropertyName.SeatCount"]);

        RuleFor(x => x.PricePerSeatOverride)
            .GreaterThanOrEqualTo(0m)
            .WithMessage(localizer["Validation.Subscription.Price.Invalid"])
            .When(x => x.PricePerSeatOverride.HasValue);

        RuleFor(x => x.ProductLimitOverride)
            .GreaterThan(0)
            .WithMessage(localizer["Validation.Subscription.ProductLimit.Invalid"])
            .When(x => x.ProductLimitOverride.HasValue);
    }
}
