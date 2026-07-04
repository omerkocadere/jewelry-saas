using KuyumSmart.Application.AiStudio.Studio.Scenes.Common;

namespace KuyumSmart.Application.AiStudio.Studio.Scenes.Create;

public sealed class CreateSceneFamilyCommandValidator : AbstractValidator<CreateSceneFamilyCommand>
{
    public CreateSceneFamilyCommandValidator()
    {
        // Key: stable URL-safe identifier — lowercase letters/digits/hyphens (normalized to lower by the handler).
        RuleFor(x => x.Key).NotEmpty().MaximumLength(100).Matches("^[A-Za-z0-9-]+$");
        RuleFor(x => x.DisplayName).NotEmpty().MaximumLength(150);
        RuleFor(x => x.Description).NotEmpty().MaximumLength(500);
        RuleFor(x => x.Category).IsInEnum();
        RuleFor(x => x.SortOrder).GreaterThanOrEqualTo(0);
        RuleFor(x => x.Content).SetValidator(new SceneContentValidator());
    }
}
