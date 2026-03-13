namespace KuyumSmart.Application.Subscriptions.Cancel;

public sealed class CancelSubscriptionCommandValidator : AbstractValidator<CancelSubscriptionCommand>
{
    public CancelSubscriptionCommandValidator(ILocalizer localizer)
    {
        RuleFor(x => x.TenantId)
            .GreaterThan(0)
            .WithMessage(localizer["Validation.TenantId.Invalid"])
            .WithName(localizer["PropertyName.TenantId"]);

        RuleFor(x => x.Reason).MaximumLength(1000).WithName(localizer["PropertyName.Reason"]);
    }
}
