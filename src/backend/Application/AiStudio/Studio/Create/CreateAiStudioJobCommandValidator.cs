namespace KuyumSmart.Application.AiStudio.Studio.Create;

public sealed class CreateAiStudioJobCommandValidator : AbstractValidator<CreateAiStudioJobCommand>
{
    public CreateAiStudioJobCommandValidator()
    {
        RuleFor(x => x.VariationCount).InclusiveBetween(1, 4);
        RuleFor(x => x.FileName).NotEmpty();
        RuleFor(x => x.Source).NotNull();
        RuleFor(x => x.PresetId).GreaterThan(0);
    }
}
