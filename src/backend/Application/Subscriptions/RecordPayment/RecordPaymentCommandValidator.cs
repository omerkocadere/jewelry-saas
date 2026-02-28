namespace KuyumSmart.Application.Subscriptions.RecordPayment;

public sealed class RecordPaymentCommandValidator : AbstractValidator<RecordPaymentCommand>
{
    public RecordPaymentCommandValidator(IValidationLocalizer localizer)
    {
        RuleFor(x => x.TenantId)
            .GreaterThan(0)
            .WithMessage(localizer["Validation.TenantId.Invalid"])
            .WithName(localizer["PropertyName.TenantId"]);

        RuleFor(x => x.Amount)
            .GreaterThan(0)
            .WithMessage(localizer["Validation.Payment.Amount.Invalid"])
            .WithName(localizer["PropertyName.Amount"]);

        // PeriodCount validation (Industry standard: Monthly max 36 months, Yearly max 3 years)
        RuleFor(x => x.PeriodCount)
            .GreaterThan(0)
            .LessThanOrEqualTo(36)
            .WithMessage(localizer["Validation.Payment.PeriodCount.TooLarge"])
            .WithName(localizer["PropertyName.PeriodCount"]);

        RuleFor(x => x.PaymentMethod)
            .IsInEnum()
            .WithMessage(localizer["Validation.PaymentMethod.Invalid"])
            .WithName(localizer["PropertyName.PaymentMethod"]);

        RuleFor(x => x.TransactionReference).MaximumLength(100).When(x => x.TransactionReference is not null);

        RuleFor(x => x.Notes).MaximumLength(1000).When(x => x.Notes is not null);
    }
}
