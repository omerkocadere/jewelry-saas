namespace KuyumSmart.Application.AiStudio.Studio.Inspirations.Promote;

public sealed class PromoteAssetToInspirationCommandValidator : AbstractValidator<PromoteAssetToInspirationCommand>
{
    public PromoteAssetToInspirationCommandValidator()
    {
        RuleFor(x => x.SourceAssetId).GreaterThan(0);

        // Matches AiStudioInspirationConfiguration's column caps.
        RuleFor(x => x.Title).NotEmpty().MaximumLength(128);
        RuleFor(x => x.Note).MaximumLength(512);

        // Same cap as AiStudioJob.UserDirection — this value ends up in a recipe the composer folds into prompts.
        RuleFor(x => x.UserDirection).MaximumLength(500);
    }
}
