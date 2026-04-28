using KuyumSmart.Domain.Payments;

namespace KuyumSmart.Application.Subscriptions.RecordPayment;

public sealed class RecordPaymentCommandValidator : AbstractValidator<RecordPaymentCommand>
{
    public RecordPaymentCommandValidator(ILocalizer localizer)
    {
        RuleFor(x => x.TenantId)
            .GreaterThan(0)
            .WithMessage(localizer["Validation.TenantId.Invalid"])
            .WithName(localizer["PropertyName.TenantId"]);

        // Amount is only validated for supplementary payments (caller-supplied).
        // Standard payments auto-compute the amount from the subscription.
        RuleFor(x => x.Amount)
            .NotNull()
            .GreaterThan(0)
            .WithMessage(localizer["Validation.Payment.Amount.Invalid"])
            .WithName(localizer["PropertyName.Amount"])
            .When(x => x.IsSupplementary);

        // Ignored for supplementary payments (no new period is created).
        RuleFor(x => x.PeriodCount)
            .GreaterThanOrEqualTo(1)
            .WithMessage(localizer["Validation.Payment.PeriodCount.Negative"])
            .LessThanOrEqualTo(36)
            .WithMessage(localizer["Validation.Payment.PeriodCount.TooLarge"])
            .WithName(localizer["PropertyName.PeriodCount"])
            .When(x => !x.IsSupplementary);

        RuleFor(x => x.PaymentMethod)
            .IsInEnum()
            .WithMessage(localizer["Validation.PaymentMethod.Invalid"])
            .WithName(localizer["PropertyName.PaymentMethod"]);

        RuleFor(x => x.TransactionReference)
            .NotEmpty()
            .WithMessage(localizer["Validation.Payment.TransactionReference.Required"])
            .When(x => x.PaymentMethod == PaymentMethod.BankTransfer);

        RuleFor(x => x.TransactionReference).MaximumLength(200);

        RuleFor(x => x.Notes).MaximumLength(1000);
    }
}
