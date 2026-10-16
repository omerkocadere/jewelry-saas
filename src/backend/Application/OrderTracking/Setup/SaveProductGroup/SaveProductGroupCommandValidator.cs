using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Application.OrderTracking.Setup.SaveProductGroup;

public sealed class SaveProductGroupCommandValidator : AbstractValidator<SaveProductGroupCommand>
{
    public SaveProductGroupCommandValidator(ILocalizer localizer)
    {
        RuleFor(x => x.KindId).GreaterThan(0).WithName(localizer["PropertyName.ProductKind"]);
        RuleFor(x => x.Name)
            .NotEmpty()
            .MaximumLength(OrderProductGroup.NameMaxLength)
            .WithName(localizer["PropertyName.Name"]);
        RuleFor(x => x.SortOrder).InclusiveBetween(0, 999).WithName(localizer["PropertyName.SortOrder"]);
    }
}
