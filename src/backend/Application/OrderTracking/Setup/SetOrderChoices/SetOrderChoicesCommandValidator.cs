using System.Linq.Expressions;
using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Application.OrderTracking.Setup.SetOrderChoices;

public sealed class SetOrderChoicesCommandValidator : AbstractValidator<SetOrderChoicesCommand>
{
    public SetOrderChoicesCommandValidator(ILocalizer localizer)
    {
        List(x => x.PlatingChoices, localizer["PropertyName.PlatingChoices"], localizer);
        List(x => x.PaymentNoteChoices, localizer["PropertyName.PaymentNoteChoices"], localizer);
        List(x => x.OrderNoteChoices, localizer["PropertyName.OrderNoteChoices"], localizer);
        // The same expression, typed as the helper takes it: FluentValidation caches a member's accessor by its
        // property type, and the list read as two types throws when the validator is built.
        Expression<Func<SetOrderChoicesCommand, IEnumerable<string>>> cancelReasons = x => x.CancelReasonChoices;
        List(cancelReasons, localizer["PropertyName.CancelReasonChoices"], localizer);

        // A cancel is picked from this list, so a tenant with none could not cancel anything.
        RuleFor(cancelReasons)
            .Must(reasons => reasons?.Any(reason => !string.IsNullOrWhiteSpace(reason)) == true)
            .WithMessage(localizer["Validation.OrderTracking.CancelReasons.Empty"])
            .WithName(localizer["PropertyName.CancelReasonChoices"]);

        RuleFor(x => x.DuplicateWindowDays)
            .InclusiveBetween(OrderTrackingSettings.DuplicateWindowMin, OrderTrackingSettings.DuplicateWindowMax)
            .WithName(localizer["PropertyName.DuplicateWindowDays"]);
    }

    private void List(
        Expression<Func<SetOrderChoicesCommand, IEnumerable<string>>> list,
        string name,
        ILocalizer localizer
    )
    {
        RuleFor(list)
            .Cascade(CascadeMode.Stop)
            .NotNull()
            .Must(choices => choices.Count() <= OrderTrackingSettings.ChoicesMax)
            .WithMessage(localizer.Format("Validation.OrderTracking.Choices.TooMany", OrderTrackingSettings.ChoicesMax))
            .WithName(name);
        RuleForEach(list).NotEmpty().MaximumLength(OrderTrackingSettings.ChoiceMaxLength).WithName(name);
    }
}
