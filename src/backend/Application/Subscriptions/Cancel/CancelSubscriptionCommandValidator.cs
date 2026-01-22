namespace KuyumSmart.Application.Subscriptions.Cancel;

public sealed class CancelSubscriptionCommandValidator : AbstractValidator<CancelSubscriptionCommand>
{
    public CancelSubscriptionCommandValidator()
    {
        RuleFor(x => x.TenantId).GreaterThan(0).WithMessage("TenantId geçerli olmalıdır.");

        RuleFor(x => x.Reason)
            .MaximumLength(1000)
            .When(x => x.Reason is not null)
            .WithMessage("İptal nedeni en fazla 1000 karakter olabilir.");
    }
}
