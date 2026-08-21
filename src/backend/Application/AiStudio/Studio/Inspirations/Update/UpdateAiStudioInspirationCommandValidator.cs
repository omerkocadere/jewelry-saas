namespace KuyumSmart.Application.AiStudio.Studio.Inspirations.Update;

public sealed class UpdateAiStudioInspirationCommandValidator : AbstractValidator<UpdateAiStudioInspirationCommand>
{
    public UpdateAiStudioInspirationCommandValidator()
    {
        RuleFor(x => x.Id).GreaterThan(0);
        RuleFor(x => x.Title).MaximumLength(128);
        RuleFor(x => x.Note).MaximumLength(512);

        // Lower bound only. The upper one is the gallery's current length, which this validator would have to
        // query for — and the handler clamps to it anyway, turning "past the end" into "last" rather than an error.
        RuleFor(x => x.SortOrder).GreaterThanOrEqualTo(1);

        // Same cap as AiStudioJob.UserDirection — this value ends up in a recipe the composer folds into prompts.
        RuleFor(x => x.UserDirection).MaximumLength(500);
    }
}
