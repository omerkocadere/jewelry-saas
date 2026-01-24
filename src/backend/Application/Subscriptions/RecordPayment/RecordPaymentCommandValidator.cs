using FluentValidation;

namespace KuyumSmart.Application.Subscriptions.RecordPayment;

public sealed class RecordPaymentCommandValidator : AbstractValidator<RecordPaymentCommand>
{
    public RecordPaymentCommandValidator()
    {
        RuleFor(x => x.TenantId).GreaterThan(0).WithMessage("TenantId geçerli olmalıdır.");

        RuleFor(x => x.Amount).GreaterThan(0).WithMessage("Ödeme tutarı sıfırdan büyük olmalıdır.");

        // PeriodCount validation (Industry standard: Monthly max 36 months, Yearly max 3 years)
        RuleFor(x => x.PeriodCount)
            .GreaterThan(0)
            .WithMessage("Dönem sayısı en az 1 olmalıdır.")
            .LessThanOrEqualTo(36)
            .WithMessage(
                "Dönem sayısı çok büyük. Aylık plan için maksimum 36 ay, yıllık plan için maksimum 3 yıl ödeme yapabilirsiniz."
            );

        RuleFor(x => x.PaymentMethod).IsInEnum().WithMessage("Geçerli bir ödeme yöntemi seçilmelidir.");

        RuleFor(x => x.TransactionReference)
            .MaximumLength(100)
            .When(x => x.TransactionReference is not null)
            .WithMessage("İşlem referansı en fazla 100 karakter olabilir.");

        RuleFor(x => x.Notes)
            .MaximumLength(1000)
            .When(x => x.Notes is not null)
            .WithMessage("Notlar en fazla 1000 karakter olabilir.");
    }
}
