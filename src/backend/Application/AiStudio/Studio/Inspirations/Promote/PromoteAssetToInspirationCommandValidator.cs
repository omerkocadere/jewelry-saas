namespace KuyumSmart.Application.AiStudio.Studio.Inspirations.Promote;

public sealed class PromoteAssetToInspirationCommandValidator : AbstractValidator<PromoteAssetToInspirationCommand>
{
    public PromoteAssetToInspirationCommandValidator()
    {
        RuleFor(x => x.SourceAssetId).GreaterThan(0);

        // Matches AiStudioInspirationConfiguration's column caps. Both optional — a curated image carries its
        // own meaning, so neither a caption nor an internal note is something to force out of the curator.
        RuleFor(x => x.Title).MaximumLength(128);
        RuleFor(x => x.Note).MaximumLength(512);

        // Same cap as AiStudioJob.UserDirection — this value ends up in a recipe the composer folds into prompts.
        RuleFor(x => x.UserDirection).MaximumLength(500);
    }
}
