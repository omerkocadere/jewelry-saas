namespace KuyumSmart.Domain.AiStudio.Studio.Presets;

/// <summary>
/// The structured, model-side recipe of a preset — everything the image provider needs to render in this
/// style, independent of catalog metadata (name, group, sort order). Bundled into one value so the entity
/// factory and the SuperAdmin edit commands stay readable. Mapped as flat columns on the preset table.
/// </summary>
/// <param name="SceneIntent">Plain-language description of the setting/staging (e.g. "on polished white marble with soft shadow").</param>
/// <param name="Lighting">Lighting setup (e.g. "soft diffused studio light from upper left, gentle reflections").</param>
/// <param name="CropSafety">How much margin to keep around the product.</param>
/// <param name="ConsistencyWeight">0–1: how strongly the original product geometry/material must be preserved. Higher = more faithful.</param>
/// <param name="NegativePack">Comma-separated things to avoid (e.g. "no text, no extra jewelry, no hands, no warped reflections").</param>
/// <param name="BasePrompt">The core positive prompt fragment composed with scene + lighting at render time.</param>
public sealed record PresetRenderProfile(
    string SceneIntent,
    string Lighting,
    CropSafety CropSafety,
    decimal ConsistencyWeight,
    string NegativePack,
    string BasePrompt
);
