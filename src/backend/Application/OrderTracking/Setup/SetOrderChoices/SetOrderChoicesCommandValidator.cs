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
