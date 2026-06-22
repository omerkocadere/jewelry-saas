using KuyumSmart.Domain.AiStudio.Studio.Presets;

namespace KuyumSmart.Application.AiStudio.Studio.Presets.Common;

/// <summary>Shared validation for the structured render profile, reused by create and update commands.</summary>
public sealed class PresetRenderProfileValidator : AbstractValidator<PresetRenderProfile>
{
    public PresetRenderProfileValidator()
    {
        RuleFor(x => x.SceneIntent).NotEmpty().MaximumLength(1000);
        RuleFor(x => x.Lighting).NotEmpty().MaximumLength(1000);
        RuleFor(x => x.CropSafety).IsInEnum();
        RuleFor(x => x.NegativePack).NotEmpty().MaximumLength(1000);
        RuleFor(x => x.BasePrompt).NotEmpty().MaximumLength(2000);
    }
}
