using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Application.OrderTracking.Setup.SaveCancelReason;

public sealed class SaveCancelReasonCommandValidator : AbstractValidator<SaveCancelReasonCommand>
{
    public SaveCancelReasonCommandValidator(ILocalizer localizer) =>
        RuleFor(x => x.Name)
            .NotEmpty()
            .MaximumLength(OrderChoice.NameMaxLength)
            .WithName(localizer["PropertyName.CancelReason"]);
}
