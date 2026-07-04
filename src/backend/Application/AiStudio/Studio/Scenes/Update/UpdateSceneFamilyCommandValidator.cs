using KuyumSmart.Application.AiStudio.Studio.Scenes.Common;

namespace KuyumSmart.Application.AiStudio.Studio.Scenes.Update;

public sealed class UpdateSceneFamilyCommandValidator : AbstractValidator<UpdateSceneFamilyCommand>
{
    public UpdateSceneFamilyCommandValidator()
    {
        RuleFor(x => x.Id).GreaterThan(0);
        RuleFor(x => x.DisplayName).NotEmpty().MaximumLength(150);
        RuleFor(x => x.Description).NotEmpty().MaximumLength(500);
        RuleFor(x => x.Category).IsInEnum();
        RuleFor(x => x.SortOrder).GreaterThanOrEqualTo(0);
        RuleFor(x => x.Content).SetValidator(new SceneContentValidator());
    }
}
