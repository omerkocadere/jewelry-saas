using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Application.OrderTracking.Setup.AddProductionStage;

public sealed class AddProductionStageCommandValidator : AbstractValidator<AddProductionStageCommand>
{
    public AddProductionStageCommandValidator(ILocalizer localizer)
    {
        RuleFor(x => x.Name)
            .NotEmpty()
            .MaximumLength(ProductionStage.NameMaxLength)
            .WithName(localizer["PropertyName.Name"]);
    }
}
