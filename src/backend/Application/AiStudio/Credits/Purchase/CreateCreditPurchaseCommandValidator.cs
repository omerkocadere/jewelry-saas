using KuyumSmart.Domain.Payments;

namespace KuyumSmart.Application.AiStudio.Credits.Purchase;

public sealed class CreateCreditPurchaseCommandValidator : AbstractValidator<CreateCreditPurchaseCommand>
{
    public CreateCreditPurchaseCommandValidator(ILocalizer localizer)
    {
        RuleFor(x => x.TenantId).GreaterThan(0);
        RuleFor(x => x.PackageId).GreaterThan(0);

        RuleFor(x => x.PaymentMethod).IsInEnum().WithMessage(localizer["Validation.PaymentMethod.Invalid"]);

        // A bank transfer must carry its dekont / gateway reference (matches subscription payments).
        RuleFor(x => x.TransactionReference)
            .NotEmpty()
            .WithMessage(localizer["Validation.Payment.TransactionReference.Required"])
            .When(x => x.PaymentMethod == PaymentMethod.BankTransfer);

        RuleFor(x => x.TransactionReference).MaximumLength(200);

        RuleFor(x => x.Notes).MaximumLength(1000);
    }
}
