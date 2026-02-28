namespace KuyumSmart.Application.Subscriptions.Cancel;

public sealed class CancelSubscriptionCommandValidator : AbstractValidator<CancelSubscriptionCommand>
{
    public CancelSubscriptionCommandValidator(IValidationLocalizer localizer)
    {
        RuleFor(x => x.TenantId)
            .GreaterThan(0)
            .WithMessage(localizer["Validation.TenantId.Invalid"])
            .WithName(localizer["PropertyName.TenantId"]);

        RuleFor(x => x.Reason)
            .MaximumLength(1000)
            .When(x => x.Reason is not null)
            .WithName(localizer["PropertyName.Reason"]);
    }
}
