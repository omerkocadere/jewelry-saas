using FluentValidation;

namespace KuyumSmart.Application.Subscriptions.Create;

public sealed class CreateSubscriptionCommandValidator : AbstractValidator<CreateSubscriptionCommand>
{
    public CreateSubscriptionCommandValidator()
    {
        RuleFor(x => x.TenantId).GreaterThan(0).WithMessage("TenantId geçerli olmalıdır.");

        RuleFor(x => x.Plan).IsInEnum().WithMessage("Geçerli bir plan seçilmelidir.");

        RuleFor(x => x.BillingCycle).IsInEnum().WithMessage("Geçerli bir faturalandırma döngüsü seçilmelidir.");
    }
}
