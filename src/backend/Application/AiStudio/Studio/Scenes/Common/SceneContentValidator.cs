using KuyumSmart.Domain.AiStudio.Studio.Scenes;

namespace KuyumSmart.Application.AiStudio.Studio.Scenes.Common;

/// <summary>Shared validation for a tile's creative content, reused by create and update commands. Mirrors the
/// entity's own invariants so authoring mistakes surface as 400s instead of 500s.</summary>
public sealed class SceneContentValidator : AbstractValidator<SceneContent>
{
    public SceneContentValidator()
    {
        RuleFor(x => x.SceneSentence).NotEmpty().MaximumLength(1000);
        RuleFor(x => x.Avoid).NotEmpty().MaximumLength(1000);

        // Empty pools would collapse Explore mode into identical draws; a tile without a light mode could never
        // render. Entries are prompt clauses — keep each within a sane bound so prompts stay in the vendor
        // sweet spot (playbook §4.1).
        RuleFor(x => x.PropPool).NotEmpty();
        RuleForEach(x => x.PropPool).NotEmpty().MaximumLength(300);
        RuleFor(x => x.PalettePool).NotEmpty();
        RuleForEach(x => x.PalettePool).NotEmpty().MaximumLength(300);
        // PlacementPool is the one OPTIONAL pool (empty = type-default placements) — only its entries are bounded.
        RuleForEach(x => x.PlacementPool).NotEmpty().MaximumLength(300);

        RuleForEach(x => x.RecommendedChannels).IsInEnum();
        RuleFor(x => x.CompatibleLightModes).NotEmpty();
        RuleForEach(x => x.CompatibleLightModes).IsInEnum();
    }
}
