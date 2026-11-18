using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Application.OrderTracking.Setup.SaveProductionStage;

public sealed class SaveProductionStageCommandValidator : AbstractValidator<SaveProductionStageCommand>
{
    public SaveProductionStageCommandValidator(ILocalizer localizer)
    {
        RuleFor(x => x.Name)
            .NotEmpty()
            .MaximumLength(ProductionStage.NameMaxLength)
            .WithName(localizer["PropertyName.Name"]);
        RuleFor(x => x.SortOrder).InclusiveBetween(0, 999).WithName(localizer["PropertyName.SortOrder"]);
        RuleFor(x => x.Color).IsInEnum().WithName(localizer["PropertyName.Color"]);
    }
}
