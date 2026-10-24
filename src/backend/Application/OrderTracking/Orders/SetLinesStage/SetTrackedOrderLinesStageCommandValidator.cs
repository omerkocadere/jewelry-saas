namespace KuyumSmart.Application.OrderTracking.Orders.SetLinesStage;

public sealed class SetTrackedOrderLinesStageCommandValidator : AbstractValidator<SetTrackedOrderLinesStageCommand>
{
    /// <summary>A day's work at the counter — Ünal Bey: "100–200 in a day" — moves in one go.</summary>
    public const int MaxLines = 200;

    public SetTrackedOrderLinesStageCommandValidator(ILocalizer localizer)
    {
        RuleFor(x => x.LineIds)
            .Cascade(CascadeMode.Stop)
            .NotEmpty()
            .Must(ids => ids.Count <= MaxLines)
            .WithMessage(localizer.Format("Validation.OrderTracking.LineIds.TooMany", MaxLines))
            .Must(ids => ids.Distinct().Count() == ids.Count)
            .WithName(localizer["PropertyName.Lines"]);
        RuleForEach(x => x.LineIds).GreaterThan(0).WithName(localizer["PropertyName.Lines"]);
        RuleFor(x => x.StageId)
            .GreaterThan(0)
            .When(x => x.StageId is not null)
            .WithName(localizer["PropertyName.Stage"]);
    }
}
