namespace KuyumSmart.Application.OrderTracking.Setup.DeleteProductionStages;

public sealed class DeleteProductionStagesCommandValidator : AbstractValidator<DeleteProductionStagesCommand>
{
    /// <summary>The most stages one delete takes — and the count read for its confirmation, which holds the same ids.</summary>
    public const int MaxStages = 1000;

    public DeleteProductionStagesCommandValidator(ILocalizer localizer)
    {
        RuleFor(x => x.StageIds)
            .Cascade(CascadeMode.Stop)
            .NotEmpty()
            .Must(ids => ids.Count <= MaxStages)
            .WithMessage(localizer.Format("Validation.OrderTracking.StageIds.TooMany", MaxStages))
            .Must(ids => ids.Distinct().Count() == ids.Count)
            .WithName(localizer["PropertyName.Stages"]);
        RuleForEach(x => x.StageIds).GreaterThan(0).WithName(localizer["PropertyName.Stages"]);
    }
}
