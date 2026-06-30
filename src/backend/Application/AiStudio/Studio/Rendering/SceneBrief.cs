using KuyumSmart.Domain.AiStudio.Studio;
using KuyumSmart.Domain.AiStudio.Studio.Presets;

namespace KuyumSmart.Application.AiStudio.Studio.Rendering;

/// <summary>The preset fields the composer needs, lifted off the <c>AiStudioPreset</c> entity so the composer
/// (Application/Infrastructure) does not depend on entity loading. Built by the runner.</summary>
public sealed record PresetBrief(
    string Key,
    PresetGroup Group,
    string Surface,
    string Lighting,
    string Mood,
    string Avoid
);

/// <summary>Everything the composer needs to produce a variation set. Channel→model/size is resolved by the
/// runner and is NOT part of the brief — the composer only shapes prompts/seeds/framings/recipes. Channel is
/// still passed so the composer can bias composition / negative space (e.g. 9:16 Story).</summary>
/// <param name="ProductMetalTone">Optional catalog metal tone (e.g. "yellow_gold", "rose_gold", "white_gold",
/// "silver" — free text, mapped leniently) so lighting can be metal-aware. Null for an ad-hoc upload not linked
/// to a product; the composer then tells the model to adapt white balance to the metal it actually sees. Wired
/// from the product catalog in a later slice.</param>
/// <param name="Reproduce">When set ("generate in the style of this image"), the composer pins this recipe's
/// scene dimensions (surface tone, lighting, depth, palette, effect) instead of sampling fresh ones, so the new
/// product takes the same look. The framing still varies across variations for useful diversity. Null for a
/// normal render.</param>
public sealed record SceneBrief(
    PresetBrief Preset,
    AiStudioChannel Channel,
    int VariationCount,
    AiStudioShotType ShotType,
    string? UserDirection,
    SeasonalTheme? SeasonalTheme,
    string? ProductMetalTone,
    RenderRecipe? Reproduce = null
);
