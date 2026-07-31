namespace KuyumSmart.Application.AiStudio.Studio.Directions.SetActive;

public sealed class SetCreativeDirectionActiveCommandValidator : AbstractValidator<SetCreativeDirectionActiveCommand>
{
    public SetCreativeDirectionActiveCommandValidator()
    {
        RuleFor(x => x.Key).NotEmpty().MaximumLength(64);
        // IsActive is a bool — both states are legitimate targets, so there is nothing to constrain.
    }
}
