namespace KuyumSmart.Application.SubscriptionPlans.Create;

public sealed class CreateSubscriptionPlanCommandValidator : AbstractValidator<CreateSubscriptionPlanCommand>
{
    public CreateSubscriptionPlanCommandValidator(ILocalizer localizer)
    {
        RuleFor(x => x.Name)
            .NotEmpty()
            .MaximumLength(100)
            .WithMessage(localizer["Validation.SubscriptionPlan.Name.Required"])
            .WithName(localizer["PropertyName.Name"]);

        RuleFor(x => x.PricePerSeat)
            .GreaterThanOrEqualTo(0m)
            .WithMessage(localizer["Validation.Subscription.Price.Invalid"])
            .WithName(localizer["PropertyName.PricePerSeat"]);

        RuleFor(x => x.DefaultProductLimit)
            .GreaterThan(0)
            .WithMessage(localizer["Validation.Subscription.ProductLimit.Invalid"])
            .WithName(localizer["PropertyName.ProductLimit"])
            .When(x => x.DefaultProductLimit.HasValue);
    }
}
