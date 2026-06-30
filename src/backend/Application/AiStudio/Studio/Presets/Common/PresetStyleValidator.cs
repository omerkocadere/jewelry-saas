using KuyumSmart.Domain.AiStudio.Studio.Presets;

namespace KuyumSmart.Application.AiStudio.Studio.Presets.Common;

/// <summary>Shared validation for the lean preset style direction, reused by create and update commands.</summary>
public sealed class PresetStyleValidator : AbstractValidator<PresetStyle>
{
    public PresetStyleValidator()
    {
        RuleFor(x => x.Surface).NotEmpty().MaximumLength(1000);
        RuleFor(x => x.Lighting).NotEmpty().MaximumLength(1000);
        RuleFor(x => x.Mood).NotEmpty().MaximumLength(500);
        RuleFor(x => x.Avoid).NotEmpty().MaximumLength(1000);
        RuleForEach(x => x.RecommendedChannels).IsInEnum();
    }
}
