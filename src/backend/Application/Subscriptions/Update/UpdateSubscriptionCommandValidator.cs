namespace KuyumSmart.Application.Subscriptions.Update;

public sealed class UpdateSubscriptionCommandValidator : AbstractValidator<UpdateSubscriptionCommand>
{
    public UpdateSubscriptionCommandValidator(ILocalizer localizer)
    {
        RuleFor(x => x.TenantId)
            .GreaterThan(0)
            .WithMessage(localizer["Validation.TenantId.Invalid"])
            .WithName(localizer["PropertyName.TenantId"]);

        RuleFor(x => x.NewPlanId)
            .GreaterThan(0)
            .When(x => x.NewPlanId.HasValue)
            .WithMessage(localizer["Validation.Subscription.Plan.Invalid"])
            .WithName(localizer["PropertyName.PlanId"]);

        RuleFor(x => x.NewBillingCycle)
            .IsInEnum()
            .When(x => x.NewBillingCycle.HasValue)
            .WithMessage(localizer["Validation.Subscription.BillingCycle.Invalid"])
            .WithName(localizer["PropertyName.BillingCycle"]);

        RuleFor(x => x.NewSeatCount)
            .GreaterThan(0)
            .When(x => x.NewSeatCount.HasValue)
            .WithMessage(localizer["Validation.Subscription.SeatCount.Invalid"])
            .WithName(localizer["PropertyName.SeatCount"]);

        RuleFor(x => x.MonthlyDiscount)
            .GreaterThanOrEqualTo(0m)
            .When(x => x.MonthlyDiscount.HasValue)
            .WithMessage(localizer["Validation.Subscription.Discount.Invalid"]);

        RuleFor(x => x.ProductLimitOverride)
            .GreaterThan(0)
            .WithMessage(localizer["Validation.Subscription.ProductLimit.Invalid"])
            .When(x => x.ProductLimitOverride.HasValue);
    }
}
