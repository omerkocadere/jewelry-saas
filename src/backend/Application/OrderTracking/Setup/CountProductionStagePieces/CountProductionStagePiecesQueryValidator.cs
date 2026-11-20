using KuyumSmart.Application.OrderTracking.Setup.DeleteProductionStages;

namespace KuyumSmart.Application.OrderTracking.Setup.CountProductionStagePieces;

public sealed class CountProductionStagePiecesQueryValidator : AbstractValidator<CountProductionStagePiecesQuery>
{
    public CountProductionStagePiecesQueryValidator(ILocalizer localizer)
    {
        const int max = DeleteProductionStagesCommandValidator.MaxStages;
        RuleFor(x => x.StageIds)
            .Cascade(CascadeMode.Stop)
            .NotEmpty()
            .Must(ids => ids.Count <= max)
            .WithMessage(localizer.Format("Validation.OrderTracking.StageIds.TooMany", max))
            .Must(ids => ids.Distinct().Count() == ids.Count)
            .WithName(localizer["PropertyName.Stages"]);
        RuleForEach(x => x.StageIds).GreaterThan(0).WithName(localizer["PropertyName.Stages"]);
    }
}
