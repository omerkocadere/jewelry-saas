namespace KuyumSmart.Application.AiStudio.Studio.Inspirations.Favorite;

public sealed class SetAiStudioInspirationFavoriteCommandValidator
    : AbstractValidator<SetAiStudioInspirationFavoriteCommand>
{
    public SetAiStudioInspirationFavoriteCommandValidator()
    {
        RuleFor(x => x.Id).GreaterThan(0);
    }
}
