namespace KuyumSmart.Application.AiStudio.Studio.Favorite;

public sealed class SetAiStudioAssetFavoriteCommandValidator : AbstractValidator<SetAiStudioAssetFavoriteCommand>
{
    public SetAiStudioAssetFavoriteCommandValidator()
    {
        RuleFor(x => x.Id).GreaterThan(0);
    }
}
