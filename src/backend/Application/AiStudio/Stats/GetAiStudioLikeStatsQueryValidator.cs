namespace KuyumSmart.Application.AiStudio.Stats;

public sealed class GetAiStudioLikeStatsQueryValidator : AbstractValidator<GetAiStudioLikeStatsQuery>
{
    public GetAiStudioLikeStatsQueryValidator()
    {
        RuleFor(x => x.Dimension).IsInEnum();
        RuleFor(x => x.JewelryType).IsInEnum();
        // Poses are type-scoped lists (a ring pose and a necklace pose never compare) — a pose table
        // without a type filter would mix apples and oranges, so the lens requires one.
        RuleFor(x => x.JewelryType).NotNull().When(x => x.Dimension == StatsDimension.Placement);
        RuleFor(x => x.To).GreaterThan(x => x.From!.Value).When(x => x.From.HasValue && x.To.HasValue);
    }
}
