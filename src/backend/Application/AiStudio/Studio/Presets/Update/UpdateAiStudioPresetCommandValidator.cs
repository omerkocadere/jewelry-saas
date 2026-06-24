using KuyumSmart.Application.AiStudio.Studio.Presets.Common;

namespace KuyumSmart.Application.AiStudio.Studio.Presets.Update;

public sealed class UpdateAiStudioPresetCommandValidator : AbstractValidator<UpdateAiStudioPresetCommand>
{
    public UpdateAiStudioPresetCommandValidator()
    {
        RuleFor(x => x.Id).GreaterThan(0);
        RuleFor(x => x.DisplayName).NotEmpty().MaximumLength(150);
        RuleFor(x => x.Description).NotEmpty().MaximumLength(500);
        RuleFor(x => x.Group).IsInEnum();
        RuleFor(x => x.SortOrder).GreaterThanOrEqualTo(0);
        RuleFor(x => x.ThumbnailKey).MaximumLength(512);

        RuleFor(x => x.Profile).NotNull().SetValidator(new PresetRenderProfileValidator());
    }
}
