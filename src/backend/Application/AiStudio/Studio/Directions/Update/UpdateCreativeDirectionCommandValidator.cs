namespace KuyumSmart.Application.AiStudio.Studio.Directions.Update;

public sealed class UpdateCreativeDirectionCommandValidator : AbstractValidator<UpdateCreativeDirectionCommand>
{
    public UpdateCreativeDirectionCommandValidator()
    {
        RuleFor(x => x.Key).NotEmpty().MaximumLength(64).Matches("^[A-Za-z0-9-]+$");
        RuleFor(x => x.DisplayName).NotEmpty().MaximumLength(128);
        RuleFor(x => x.Description).NotEmpty().MaximumLength(512);
        RuleFor(x => x.SortOrder).GreaterThanOrEqualTo(0);
        RuleFor(x => x.DirectionSentence).NotEmpty().MaximumLength(1024);
        RuleFor(x => x.Avoid).NotEmpty().MaximumLength(512);
        // NotNull, not just IsInEnum: an omitted property deserializes to Grounded, which IS a valid enum value,
        // so IsInEnum alone would wave through a silent reset of a Seamless/ConceptLed direction.
        RuleFor(x => x.SurfaceMode).NotNull().IsInEnum();
        RuleFor(x => x.SubjectScale).NotNull().IsInEnum();
    }
}
