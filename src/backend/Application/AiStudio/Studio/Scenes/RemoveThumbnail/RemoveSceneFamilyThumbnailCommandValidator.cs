namespace KuyumSmart.Application.AiStudio.Studio.Scenes.RemoveThumbnail;

public sealed class RemoveSceneFamilyThumbnailCommandValidator : AbstractValidator<RemoveSceneFamilyThumbnailCommand>
{
    public RemoveSceneFamilyThumbnailCommandValidator()
    {
        RuleFor(x => x.Id).GreaterThan(0);
    }
}
