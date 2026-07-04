namespace KuyumSmart.Application.AiStudio.Studio.Scenes.SetActive;

public sealed class SetSceneFamilyActiveCommandValidator : AbstractValidator<SetSceneFamilyActiveCommand>
{
    public SetSceneFamilyActiveCommandValidator()
    {
        RuleFor(x => x.Id).GreaterThan(0);
        // IsActive is a bool — both states are legitimate targets, so there is nothing to constrain.
    }
}
