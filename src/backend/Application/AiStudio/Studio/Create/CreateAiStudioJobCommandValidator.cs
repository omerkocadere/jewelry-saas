namespace KuyumSmart.Application.AiStudio.Studio.Create;

public sealed class CreateAiStudioJobCommandValidator : AbstractValidator<CreateAiStudioJobCommand>
{
    public CreateAiStudioJobCommandValidator()
    {
        RuleFor(x => x.VariationCount).InclusiveBetween(1, 4);
        RuleFor(x => x.FileName).NotEmpty();
        RuleFor(x => x.Source).NotNull();

        // A normal render must pick a preset; recipe-reuse derives the preset from the source asset, so PresetId
        // is not required (and is ignored) in that mode.
        RuleFor(x => x.PresetId).GreaterThan(0).When(x => x.SourceRecipeAssetId is null);
        // When reproducing a look, the source asset id must be a real id.
        RuleFor(x => x.SourceRecipeAssetId).GreaterThan(0).When(x => x.SourceRecipeAssetId.HasValue);

        // Channel-aware inputs. Channel is required and must be a known value (it drives cost + output size).
        RuleFor(x => x.Channel).IsInEnum();
        RuleFor(x => x.ShotType).IsInEnum();
        // Nullable enum: IsInEnum passes when null (theme is optional and only meaningful for the Seasonal preset).
        RuleFor(x => x.SeasonalTheme).IsInEnum();
        // Matches the UserDirection column limit (AiStudioJobConfiguration). Null/blank is allowed (passes).
        RuleFor(x => x.UserDirection).MaximumLength(500);
    }
}
