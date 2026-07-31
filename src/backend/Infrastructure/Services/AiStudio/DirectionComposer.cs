using KuyumSmart.Application.AiStudio.Studio.Rendering;
using KuyumSmart.Application.Common.Interfaces.AiStudio;
using KuyumSmart.Domain.AiStudio.Studio;
using KuyumSmart.Domain.AiStudio.Studio.Directions;

namespace KuyumSmart.Infrastructure.Services.AiStudio;

/// <summary>Deterministic set-level "art director" (spec §5, Motor v2): no LLM in the composer itself — it turns
/// the planner's per-variation <see cref="CreativeScenePlan"/>s (the creative layer, from <see cref="ICreativeSetPlanner"/>
/// or its fallback) plus a code-owned <see cref="AngleFreedom"/> budget into concrete prompts. The
/// identity/protection layer is emitted on a SEPARATE <see cref="RenderVariation.SystemPrompt"/> channel rather
/// than folded into the creative prompt, so the planner's language never has to smuggle lock-down rules
/// inline.</summary>
public sealed class DirectionComposer : ISceneComposer
{
    public IReadOnlyList<RenderVariation> Compose(CreativeBrief brief)
    {
        var direction = brief.UserDirection is { Length: > 0 } d ? JewelryIdentityRules.NormalizeDirection(d) : null;
        if (string.IsNullOrWhiteSpace(direction)) direction = null;
        direction ??= brief.Reproduce?.UserDirection; // reproduce carries the source's free-text when the new job has none
        var count = Math.Clamp(brief.VariationCount, 1, brief.Plans.Count);

        var list = new List<RenderVariation>(count);
        for (var i = 0; i < count; i++)
        {
            // Plan is a reference type, so a legacy recipe with no stored Plan degrades cleanly to a fresh one.
            // Angle is a non-nullable enum — gate its pin on the SAME condition (a real reproduced plan) so a
            // legacy row doesn't silently pin default(AngleFreedom) = SourceClose instead of drawing fresh.
            var reproducedPlan = brief.Reproduce?.Plan;
            var plan = reproducedPlan ?? brief.Plans[i];
            var angle = reproducedPlan is not null ? brief.Reproduce!.Angle : AngleBudget.For(i);
            var prompt = BuildPrompt(brief, plan, angle, direction);
            var system = BuildSystemPrompt(brief.JewelryType, brief.MetalColour);
            var seed = JewelryIdentityRules.StableSeed($"{brief.JobId}:{i}");
            var recipe = new RenderRecipe(brief.Direction.Key, plan, angle, direction);
            list.Add(new RenderVariation(prompt, system, seed, recipe.ToJson(), angle));
        }
        return list;
    }

    public RenderVariation ComposeEdit(EditBrief brief)
    {
        var prompt =
            $"Edit the provided image: {brief.Instruction.Trim()}. "
            + "Change nothing else — keep the existing scene, lighting and composition exactly.";
        var system = BuildSystemPrompt(brief.JewelryType, MetalColour.Unknown); // edits never re-run vision — no colour to lock
        var seed = JewelryIdentityRules.StableSeed($"edit:{brief.JobId}");
        // The recipe passes through verbatim (the look is unchanged) and so does its angle — the caller reads it
        // from the source asset's own column, the same source the upscale path uses. No recipe re-parse here.
        return new RenderVariation(prompt, system, seed, brief.RecipeJson, brief.Angle);
    }

    // Each clause is one unbroken line: the tests assert on exact phrases, and a wrapped literal would smuggle
    // newlines into the middle of them.
    private const string AngleAnchored =
        "Use the source view as a geometric anchor; keep the piece's original viewing perspective, and do not invent surfaces not visible in the source.";

    private const string AngleSubtle =
        "Use the source view as a geometric anchor; you may make a subtle, plausible adjustment to the piece's orientation or viewing perspective when it improves the composition, keeping the same principal visible surfaces. Do not reveal or invent hidden geometry; when uncertain, stay close to the source view.";

    private const string Reframe =
        "Reframe the shot for this composition — do not keep the source photo's crop or the piece's size within it: present the piece as the clear subject with comfortable, balanced margin on every side, never filling the frame edge-to-edge nor letting the piece touch or bleed past the edges.";

    // Grounding is the direction's call, not the planner's prose (SurfaceMode). Keying it off the plan's free-text
    // concept — as an inline "unless it's a floating composition" escape hatch did — is a probabilistic bank shot
    // that misses entirely on the deterministic fallback path, where every plan names a surface and none mentions
    // floating. These three clauses are mutually exclusive by construction, so no prompt can order and forbid a
    // contact shadow at once.
    private const string GroundedSurface =
        "Ground the piece believably on the described surface: it rests in natural contact with it, with a soft contact shadow where they meet, and picks up only the reflections that surface would genuinely produce.";

    private const string SeamlessSurface =
        "Present the piece as a clean cutout on the seamless background: nothing beneath it, no pedestal or table, no contact shadow and no environmental reflections — only the piece's own form and the natural highlights of its own material.";

    private const string ConceptLedSurface =
        "Place the piece as the concept demands — resting on a believable surface with a soft contact shadow, or deliberately suspended when that is the idea — and give it only the reflections its actual surroundings would produce.";

    private static string BuildPrompt(CreativeBrief brief, CreativeScenePlan p, AngleFreedom angle, string? user)
    {
        var def = AiStudioChannels.Definition(brief.Channel);
        var angleClause = angle == AngleFreedom.Subtle ? AngleSubtle : AngleAnchored;
        var surfaceClause = brief.Direction.Surface switch
        {
            SurfaceMode.Seamless => SeamlessSurface,
            SurfaceMode.ConceptLed => ConceptLedSurface,
            _ => GroundedSurface,
        };
        var userClause = string.IsNullOrWhiteSpace(user) ? "" : $" Incorporate the jeweler's direction: {user!.Trim()}.";

        return $"Edit the provided image into a premium jewelry campaign photo set in {brief.Direction.Sentence}. "
            + $"Scene: {p.Concept}, on {p.Surface}. Composition: {p.Composition}. Lighting: {p.Lighting}. "
            + $"Colour: {p.ColorRelation}. Props: {p.PropApproach}. "
            + $"{angleClause} Integrate the piece into the scene with restrained styling. {Reframe} {surfaceClause} "
            + "Light it throughout with professional jewelry lighting that preserves the true metal colour. "
            + $"Render for a {def.Width}:{def.Height} composition.{userClause} "
            + JewelryIdentityRules.EndGuardMainPrompt(brief.Direction.Avoid);
    }

    // system_prompt carries the identity/protection layer (higher-priority channel, NOT a guarantee). The
    // metal-colour lock sits between identity and the end guard; it collapses to nothing (via the Where filter)
    // for Unknown/Other colours, so no double space leaks into the joined prompt.
    private static string BuildSystemPrompt(JewelryType type, MetalColour colour)
    {
        var parts = new[]
        {
            JewelryIdentityRules.IdentityLock(type),
            JewelryIdentityRules.MetalColourLock(colour),
            JewelryIdentityRules.EndGuard(type),
        };
        return string.Join(" ", parts.Where(p => !string.IsNullOrEmpty(p)));
    }
}
