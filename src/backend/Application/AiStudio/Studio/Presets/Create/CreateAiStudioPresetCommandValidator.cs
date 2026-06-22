using KuyumSmart.Application.AiStudio.Studio.Presets.Common;

namespace KuyumSmart.Application.AiStudio.Studio.Presets.Create;

public sealed class CreateAiStudioPresetCommandValidator : AbstractValidator<CreateAiStudioPresetCommand>
{
    public CreateAiStudioPresetCommandValidator()
    {
        RuleFor(x => x.Key).NotEmpty().MaximumLength(100);
        RuleFor(x => x.DisplayName).NotEmpty().MaximumLength(150);
        RuleFor(x => x.Description).NotEmpty().MaximumLength(500);
        RuleFor(x => x.Group).IsInEnum();
        RuleFor(x => x.SortOrder).GreaterThanOrEqualTo(0);
        RuleFor(x => x.ThumbnailKey).MaximumLength(512);

        RuleFor(x => x.Profile).NotNull().SetValidator(new PresetRenderProfileValidator());
    }
}
