using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Application.OrderTracking.Setup.SavePaymentNote;

public sealed class SavePaymentNoteCommandValidator : AbstractValidator<SavePaymentNoteCommand>
{
    public SavePaymentNoteCommandValidator(ILocalizer localizer) =>
        RuleFor(x => x.Name)
            .NotEmpty()
            .MaximumLength(OrderChoice.NameMaxLength)
            .WithName(localizer["PropertyName.PaymentNote"]);
}
