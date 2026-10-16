using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Application.OrderTracking.Setup.SaveProductKind;

public sealed class SaveProductKindCommandValidator : AbstractValidator<SaveProductKindCommand>
{
    public SaveProductKindCommandValidator(ILocalizer localizer)
    {
        RuleFor(x => x.Name)
            .NotEmpty()
            .MaximumLength(OrderProductKind.NameMaxLength)
            .WithName(localizer["PropertyName.Name"]);
        RuleFor(x => x.SortOrder).InclusiveBetween(0, 999).WithName(localizer["PropertyName.SortOrder"]);
    }
}
