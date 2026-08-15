namespace KuyumSmart.Application.AiStudio.Studio.Directions.Create;

public sealed class CreateCreativeDirectionCommandValidator : AbstractValidator<CreateCreativeDirectionCommand>
{
    public CreateCreativeDirectionCommandValidator()
    {
        // Key: stable URL-safe identifier — lowercase letters/digits/hyphens (normalized to lower by the handler).
        RuleFor(x => x.Key).NotEmpty().MaximumLength(64).Matches("^[A-Za-z0-9-]+$");
        RuleFor(x => x.DisplayName).NotEmpty().MaximumLength(128);
        RuleFor(x => x.Description).NotEmpty().MaximumLength(512);
        RuleFor(x => x.SortOrder).GreaterThanOrEqualTo(0);
        RuleFor(x => x.DirectionSentence).NotEmpty().MaximumLength(1024);
        RuleFor(x => x.Avoid).NotEmpty().MaximumLength(512);
        // Non-nullable with a Grounded default here (unlike Update): a brand-new direction has no prior value to
        // silently destroy, and grounded is the right default for a scene-bearing world.
        RuleFor(x => x.SurfaceMode).IsInEnum();
        RuleFor(x => x.SubjectScale).IsInEnum();
    }
}
