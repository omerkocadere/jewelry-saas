using KuyumSmart.Domain.Payments;
using KuyumSmart.Domain.Subscriptions;

namespace KuyumSmart.Application.Subscriptions.RecordPayment;

public sealed class RecordPaymentCommandValidator : AbstractValidator<RecordPaymentCommand>
{
    public RecordPaymentCommandValidator(ILocalizer localizer)
    {
        RuleFor(x => x.TenantId)
            .GreaterThan(0)
            .WithMessage(localizer["Validation.TenantId.Invalid"])
            .WithName(localizer["PropertyName.TenantId"]);

        // The amount is the admin's to say, for both kinds — see RecordPaymentCommand. A period may be opened at
        // 0 (a tenant that pays nothing), but the 0 is said; a supplementary payment is more than nothing.
        RuleFor(x => x.Amount)
            .NotNull()
            .GreaterThanOrEqualTo(0)
            .WithMessage(localizer["Validation.Payment.Amount.Required"])
            .WithName(localizer["PropertyName.Amount"])
            .When(x => !x.IsSupplementary);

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
            .LessThanOrEqualTo(Subscription.MaxMonthsPerPayment)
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
