using System.Text;
using KuyumSmart.Application.AiStudio.Studio.Rendering;
using KuyumSmart.Application.Common.Interfaces.AiStudio;
using KuyumSmart.Domain.AiStudio.Studio;

namespace KuyumSmart.Infrastructure.Services.AiStudio;

/// <summary>
/// Default <see cref="ISceneComposer"/>: builds N vendor-aligned variation prompts from a scene tile
/// (AI-JEWELRY-IMAGE-PLAYBOOK.md §5.4 — verb+scene, identity lock EARLY, type-aware placement, light+role
/// composition, short "do not" repeat LAST). Variety is CONCRETE: each Explore variation draws a different
/// palette/props/placement from the tile's own pools, seeded per job (<c>StableSeed(sceneKey:jobId)</c>) so two
/// jobs on the same tile diverge. Light mood is a separate axis (<see cref="LightMode"/>, expanded via
/// <see cref="JewelryRenderRules.LightClause"/>). Pure + deterministic: same brief → same plan. No LLM, no I/O.
/// </summary>
public sealed class TemplateSceneComposer : ISceneComposer
{
    public IReadOnlyList<RenderVariation> Compose(SceneBrief brief)
    {
        ArgumentNullException.ThrowIfNull(brief);

        var count = Math.Clamp(brief.VariationCount, 1, 4);
        var direction = JewelryRenderRules.NormalizeDirection(brief.UserDirection);
        // Job-based seed (playbook §5.6): same tile, different job → different draws.
        var jobSeed = JewelryRenderRules.StableSeed($"{brief.Scene.Key}:{brief.JobId}");
        var roleOrder = JewelryRenderRules.RoleOrderFor(brief.Channel);

        var variations = new List<RenderVariation>(count);
        for (var i = 0; i < count; i++)
        {
            // Mask keeps the persisted/provider-bound seed non-negative even for a hash at the top of the range.
            var seed = (jobSeed + i) & int.MaxValue;
            var role = brief.PinnedRole ?? roleOrder[i % roleOrder.Length];
            var recipe = ResolveRecipe(brief, jobSeed, i, direction);
            var prompt = BuildPrompt(brief, recipe, role);

            // Role rides as structured metadata (not just in the prompt) for asset audit; excluded from the
            // recipe since reproduce re-varies roles.
            variations.Add(new RenderVariation(prompt, seed, role, recipe.ToJson()));
        }

        return variations;
    }

    /// <summary>
    /// Iterate-edit prompt (playbook §5.7): exactly ONE instructed change to a finished render. Same vendor
    /// shape (verb first, scope guard, identity lock, short closing repeat) but no scene/placement/light
    /// composition — those already exist in the input and preserving them IS the job. Role and recipe pass
    /// through verbatim (composition/look must not change).
    /// </summary>
    public RenderVariation ComposeEdit(EditBrief brief)
    {
        ArgumentNullException.ThrowIfNull(brief);

        // The typed noun rides in via IdentityLock/EndGuard; the verb sentence stays product-agnostic on purpose
        // (the instruction may target a prop or the background, not the piece).
        var prompt =
            $"Using the provided image, make exactly one change: {brief.Instruction}. "
            + "Keep everything else in the image exactly the same — the scene, background, composition, "
            + "camera angle, colours and lighting. "
            + $"{JewelryRenderRules.IdentityLock(brief.JewelryType)} "
            + $"{JewelryRenderRules.EndGuard(brief.JewelryType)}";

        var seed = JewelryRenderRules.StableSeed($"edit:{brief.JobId}");
        return new RenderVariation(prompt, seed, brief.Role, brief.RecipeJson);
    }

    /// <summary>
    /// Resolves one variation's concrete scene decisions. Three paths:
    /// <list type="bullet">
    /// <item><b>Reproduce</b> ("in this style"): pins the source recipe verbatim; a direction typed on the new
    /// job overrides the stored one.</item>
    /// <item><b>Consistent</b>: draws once (index 0), holds it across the set — only roles vary.</item>
    /// <item><b>Explore</b> (default): a distinct draw per variation.</item>
    /// </list>
    /// The light clause is DRAWN from the tile's compatible modes like any other card (salt 14, catalog v2 —
    /// the user is never asked for light); Consistent holds one light across the set, and the recipe stores the
    /// clause verbatim so reproduce pins the exact light.
    /// </summary>
    private static RenderRecipe ResolveRecipe(SceneBrief brief, int jobSeed, int index, string? direction)
    {
        // A tile whose placement IS the scene (Levitation = floating, Still Water = a dry stage) owns its
        // placements outright — the type pool's "lying flat on the surface" would contradict the scene sentence.
        var placements =
            brief.Scene.PlacementPool.Count > 0
                ? brief.Scene.PlacementPool
                : JewelryRenderRules.PlacementsFor(brief.JewelryType);

        if (brief.Reproduce is { } source)
            return source with { UserDirection = direction ?? source.UserDirection };

        var drawIndex = brief.Mode == VariationMode.Consistent ? 0 : index;
        return new RenderRecipe(
            Scene: brief.Scene.Key,
            Placement: JewelryRenderRules.PickVaried(placements, jobSeed, salt: 11, drawIndex),
            Lighting: JewelryRenderRules.LightClause(
                JewelryRenderRules.PickVaried(brief.Scene.LightModes, jobSeed, salt: 14, drawIndex)
            ),
            Palette: JewelryRenderRules.PickVaried(brief.Scene.PalettePool, jobSeed, salt: 12, drawIndex),
            Props: JewelryRenderRules.PickVaried(brief.Scene.PropPool, jobSeed, salt: 13, drawIndex),
            UserDirection: direction
        );
    }

    /// <summary>
    /// Builds the vendor-aligned prompt (playbook §5.4, 5-6 sentences):
    /// <c>verb+scene → identity lock (EARLY) → placement+scale → light+role → [user] → short repeat</c>.
    /// Every sentence reads from the resolved recipe, so a reproduced prompt is the pinned look verbatim.
    /// </summary>
    private static string BuildPrompt(SceneBrief brief, RenderRecipe recipe, CompositionRole role)
    {
        var type = brief.JewelryType;
        var noun = JewelryRenderRules.TypeNoun(type);

        var sb = new StringBuilder();

        // 1. Verb + concrete scene (Google: lead with a verb, describe don't list). Scene sentence carries
        //    materials/mood; the drawn palette/props complete it.
        sb.Append("Replace the entire background and scene behind the ")
            .Append(noun)
            .Append(" with ")
            .Append(brief.Scene.SceneSentence)
            .Append(", ")
            .Append(recipe.Palette)
            .Append(", ")
            .Append(recipe.Props)
            .Append('.');

        // 2. Identity lock — EARLY, the most important sentence (Google canonical pattern + type-specific tail).
        sb.Append(' ').Append(JewelryRenderRules.IdentityLock(type));

        // 3. Placement + scale reality: contact shadow (4/22) + true real-world size (FormaNova: scale = 27%).
        //    The shadow clause is adjective-free — its CHARACTER (soft vs crisp) belongs to the light clause
        //    alone, so a HardShadow draw never fights a hardcoded "soft". Scene-owned placements (Levitation,
        //    Still Water) skip it entirely: their cards carry their own grounding language, and "resting with a
        //    contact shadow" would contradict a floating piece.
        sb.Append(" Place ")
            .Append(JewelryRenderRules.Pronoun(type))
            .Append(' ')
            .Append(recipe.Placement);
        if (brief.Scene.PlacementPool.Count == 0)
            sb.Append(", grounded by a natural contact shadow");
        sb.Append(", at ").Append(JewelryRenderRules.Possessive(type)).Append(" true real-world size.");

        // 4. Light mood (recipe-pinned clause) + the role's purpose-built composition (vertical channels keep
        //    top space clean).
        sb.Append(" Light the scene with ")
            .Append(recipe.Lighting)
            .Append(" — composed as ")
            .Append(JewelryRenderRules.RoleComposition(role));
        if (brief.Channel == AiStudioChannel.StoryReels)
            sb.Append(", arranged vertically with clean negative space at the top");
        sb.Append('.');

        // 5. The jeweler's direction — before the end guard, so the guard always has the final word.
        if (recipe.UserDirection is not null)
            sb.Append(" Creative direction from the jeweler: ").Append(recipe.UserDirection).Append('.');

        // 6. Short closing repeat (OpenAI: repeat the preserve list; kept to one sentence).
        sb.Append(' ').Append(JewelryRenderRules.EndGuard(type, brief.Scene.Avoid));

        return sb.ToString();
    }
}
