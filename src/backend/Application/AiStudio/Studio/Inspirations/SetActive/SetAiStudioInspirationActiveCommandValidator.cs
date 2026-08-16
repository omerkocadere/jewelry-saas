namespace KuyumSmart.Application.AiStudio.Studio.Inspirations.SetActive;

public sealed class SetAiStudioInspirationActiveCommandValidator
    : AbstractValidator<SetAiStudioInspirationActiveCommand>
{
    public SetAiStudioInspirationActiveCommandValidator()
    {
        RuleFor(x => x.Id).GreaterThan(0);
    }
}
