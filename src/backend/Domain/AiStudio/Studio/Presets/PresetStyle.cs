namespace KuyumSmart.Domain.AiStudio.Studio.Presets;

/// <summary>
/// The lean "aesthetic direction" of a preset — what the scene composer anchors on, NOT a full prompt. The
/// composer (TemplateSceneComposer) expands this into per-variation prompts by sampling variety dimensions and
/// layering jewelry-photography intelligence + product-fidelity guardrails. Bundled into one value so the entity
/// factory and the SuperAdmin edit commands stay readable. Mapped as flat columns on the preset table;
/// <see cref="RecommendedChannels"/> is stored as a JSON list (EF primitive collection).
/// </summary>
/// <param name="Surface">Signature surface/background, e.g. "polished black acrylic with a controlled mirror reflection".</param>
/// <param name="Lighting">Signature lighting, e.g. "single soft spotlight, rim light, deep elegant falloff".</param>
/// <param name="Mood">Short style/palette descriptor, e.g. "dramatic premium editorial".</param>
/// <param name="Avoid">Preset-specific negatives. Universal no-human / identity-preservation rules live in the
/// composer's shared guardrails, not here.</param>
/// <param name="RecommendedChannels">Channels this preset suits — drives gallery highlighting and one-click auto-mix.</param>
public sealed record PresetStyle(
    string Surface,
    string Lighting,
    string Mood,
    string Avoid,
    IReadOnlyList<AiStudioChannel> RecommendedChannels
);
