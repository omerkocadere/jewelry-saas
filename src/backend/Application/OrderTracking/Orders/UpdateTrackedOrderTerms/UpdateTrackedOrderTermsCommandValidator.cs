using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Application.OrderTracking.Orders.UpdateTrackedOrderTerms;

public sealed class UpdateTrackedOrderTermsCommandValidator : AbstractValidator<UpdateTrackedOrderTermsCommand>
{
    public UpdateTrackedOrderTermsCommandValidator(ILocalizer localizer)
    {
        RuleFor(x => x.Note).MaximumLength(TrackedOrder.NoteMaxLength).WithName(localizer["PropertyName.Note"]);
        RuleFor(x => x.PaymentNote)
            .MaximumLength(TrackedOrder.NoteMaxLength)
            .WithName(localizer["PropertyName.PaymentNote"]);
        RuleFor(x => x.GiftNote).MaximumLength(TrackedOrder.NoteMaxLength).WithName(localizer["PropertyName.GiftNote"]);
    }
}
