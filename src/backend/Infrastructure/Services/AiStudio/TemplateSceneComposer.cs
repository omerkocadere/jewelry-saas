using System.Text;
using KuyumSmart.Application.AiStudio.Studio.Rendering;
using KuyumSmart.Application.Common.Interfaces.AiStudio;
using KuyumSmart.Domain.AiStudio.Studio;
using KuyumSmart.Domain.AiStudio.Studio.Presets;

namespace KuyumSmart.Infrastructure.Services.AiStudio;

/// <summary>
/// Default <see cref="ISceneComposer"/>: builds N genuinely-different jewelry-grade variation prompts from a
/// preset by sampling variety dimensions within the preset's family (<see cref="JewelryRenderRules"/>), assigning
/// a balanced spread of <see cref="JewelryFraming"/>s, layering metal-aware jewelry intelligence, and appending the
/// fidelity guardrails (which a sanitized user direction cannot override). Pure + deterministic: the per-variation
/// seed is a stable hash of the preset key offset by the variation index, so the same brief always yields the same
/// plan (reproducible + reviewable). No LLM, no I/O.
/// </summary>
public sealed class TemplateSceneComposer : ISceneComposer
{
    public IReadOnlyList<RenderVariation> Compose(SceneBrief brief)
    {
        ArgumentNullException.ThrowIfNull(brief);

        var count = Math.Clamp(brief.VariationCount, 1, 4);
        var direction = JewelryRenderRules.NormalizeDirection(brief.UserDirection);
        var baseSeed = JewelryRenderRules.StableSeed(brief.Preset.Key);
        var isSeasonal = brief.Preset.Group == PresetGroup.Seasonal;

        // Loop-invariant across variations (depend only on the brief, never on the per-variation seed/framing):
        // resolve once. The seasonal flavour keys off the preset group + theme — identical for every variation.
        var metal = JewelryRenderRules.MetalGuidance;
        var seasonal = isSeasonal ? JewelryRenderRules.SeasonalFlavor(brief.SeasonalTheme) : null;

        var variations = new List<RenderVariation>(count);
        for (var i = 0; i < count; i++)
        {
            // Mask to stay non-negative: baseSeed is in [0, int.MaxValue], so baseSeed + i could overflow to a
            // negative value for a preset whose hash sits at the very top of the range — and a negative seed would
            // be persisted on the asset and forwarded to the provider. The mask is a no-op for every normal seed.
            var seed = (baseSeed + i) & int.MaxValue;
            var framing = ResolveFraming(i, brief.ShotType, brief.Channel);
            var recipe = SampleRecipe(brief.Reproduce, seed);
            var composition = JewelryRenderRules.CompositionFor(brief.Channel, framing);

            var prompt = BuildPrompt(brief.Preset, framing, recipe, metal, composition, seasonal, direction);
            // Framing is carried as a structured field (not just baked in the prompt) so the runner can persist it
            // as audit metadata on the asset; the recipe stays mood-only (reproduce re-varies framing by design).
            variations.Add(new RenderVariation(prompt, seed, framing, recipe.ToJson()));
        }

        return variations;
    }

    /// <summary>
    /// The scene "mood" for one variation, as a <see cref="RenderRecipe"/> (the same five dimensions we store and
    /// later reproduce). Reproduce ("in the style of this image") returns the source recipe verbatim so the new
    /// product takes the same look; a normal render samples a fresh deterministic value per dimension from the seed.
    /// The framing is resolved separately and still varies per variation, so even a reproduced set offers useful angles.
    /// </summary>
    private static RenderRecipe SampleRecipe(RenderRecipe? reproduce, int seed) =>
        reproduce
        ?? new RenderRecipe(
            JewelryRenderRules.SurfaceTone(seed),
            JewelryRenderRules.LightDirection(seed),
            JewelryRenderRules.Depth(seed),
            JewelryRenderRules.Palette(seed),
            JewelryRenderRules.Effect(seed)
        );

    /// <summary>Maps the jeweler's shot-type choice to this variation's framing. A pinned shot type maps 1:1 to the
    /// same framing on every variation (same-name match); <see cref="AiStudioShotType.Auto"/> instead cycles the
    /// channel-ranked spread (<see cref="JewelryRenderRules.FramingOrderFor"/>) so the most valuable framing for the
    /// channel leads and a multi-variation set is a deliberate range, not near-duplicates.</summary>
    private static JewelryFraming ResolveFraming(int index, AiStudioShotType shot, AiStudioChannel channel) =>
        shot switch
        {
            AiStudioShotType.Hero => JewelryFraming.Hero,
            AiStudioShotType.FlatLay => JewelryFraming.FlatLay,
            AiStudioShotType.Macro => JewelryFraming.Macro,
            AiStudioShotType.Floating => JewelryFraming.Floating,
            // Auto (and any future non-pinned value): no fixed framing → cycle the channel-ranked order.
            _ => AutoFraming(index, channel),
        };

    /// <summary>Cycles the channel-ranked framing order for an Auto shot. Indexes modulo the order's actual length
    /// (not a hardcoded 4), so a future channel order of a different size can never read out of bounds.</summary>
    private static JewelryFraming AutoFraming(int index, AiStudioChannel channel)
    {
        var order = JewelryRenderRules.FramingOrderFor(channel);
        return order[index % order.Length];
    }

    private static string BuildPrompt(
        PresetBrief preset,
        JewelryFraming framing,
        RenderRecipe recipe,
        string metal,
        string composition,
        string? seasonal,
        string? direction
    )
    {
        var sb = new StringBuilder();
        sb.Append(JewelryRenderRules.FramingOpener(framing)).Append('.');
        sb.Append(" Surface: ").Append(preset.Surface).Append(" with ").Append(recipe.SurfaceTone).Append('.');
        sb.Append(" Lighting: ")
            .Append(preset.Lighting)
            .Append(", ")
            .Append(recipe.Lighting)
            .Append(", ")
            .Append(recipe.DepthOfField)
            .Append('.');
        sb.Append(" Style: ").Append(preset.Mood).Append(", ").Append(recipe.Palette).Append('.');
        // Capitalize the metal-guidance sentence.
        sb.Append(' ').Append(char.ToUpperInvariant(metal[0])).Append(metal.AsSpan(1)).Append('.');
        sb.Append(" Composition: ").Append(composition).Append('.');
        sb.Append(" Effect: ").Append(recipe.Effect).Append('.');
        if (seasonal is not null)
            sb.Append(" Occasion: ").Append(seasonal).Append('.');
        // User direction comes BEFORE the guardrails so the guardrails always have the final word.
        if (direction is not null)
            sb.Append(" Creative direction: ").Append(direction).Append('.');
        sb.Append(' ').Append(JewelryRenderRules.Guardrails);
        sb.Append("\n\nAvoid: ").Append(preset.Avoid).Append('.');
        return sb.ToString();
    }
}
