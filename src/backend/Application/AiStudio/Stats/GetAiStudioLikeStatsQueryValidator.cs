namespace KuyumSmart.Application.AiStudio.Stats;

public sealed class GetAiStudioLikeStatsQueryValidator : AbstractValidator<GetAiStudioLikeStatsQuery>
{
    public GetAiStudioLikeStatsQueryValidator()
    {
        RuleFor(x => x.Dimension).IsInEnum();
        RuleFor(x => x.JewelryType).IsInEnum();
        RuleFor(x => x.To).GreaterThan(x => x.From!.Value).When(x => x.From.HasValue && x.To.HasValue);
    }
}
