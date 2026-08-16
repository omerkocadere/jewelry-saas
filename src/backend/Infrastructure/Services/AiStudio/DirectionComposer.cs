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
        // Identity/protection is a per-SET fact: it reads only the detected jewelry type and metal colour, which
        // are the same for every variation. Built once, outside the loop, so the shape of the code says so too.
        var system = BuildSystemPrompt(brief.JewelryType, brief.MetalColour);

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

    // This clause used to end "…with restrained styling", which read as an order to strip the scene bare — one of
    // four places that independently pushed the render toward an empty backdrop. Props are kept SECONDARY here
    // (and by the system prompt's end guard), never suppressed: the planner's propApproach is meant to land in
    // frame. "Integrate the piece into the scene" survives verbatim — it is what stops a pasted-on cutout look.
    private const string SceneStyling =
        "Integrate the piece into the scene as a fully styled campaign shot rather than a bare object on an empty background: the planned props belong in frame, arranged with intent and always secondary to the piece.";

    // Positively framed, per Google's stated best practice ("describe what you want, not what you don't want"):
    // the old wording led with "do not keep the source photo's crop … never let the piece bleed past the edges".
    private const string Reframe =
        "Compose the frame fresh for this scene instead of inheriting the source photograph's crop, keeping the whole piece inside the frame with clear even margin on every side.";

    // Subject scale is the direction's call (SubjectScale), never one order shared by every world: a marketplace
    // packshot and an editorial spread need opposite answers.
    //
    // These are SHOT TYPES, not fractions. The clause used to order "about one third of the frame's long edge"
    // and the render came back at ~50% every time: a numeric ratio is not in an image model's visual vocabulary,
    // so it degrades to "make it biggish". Google's guide names framing the way a photographer does — "medium-full
    // shot, center-framed" — and lists "control the camera with photographic and cinematic terms" as one of its
    // four best practices. Same intent, expressed in language the model actually resolves.
    private const string ShotBalanced =
        "medium-wide product shot, the piece unmistakably the subject with the scene and its open space breathing around it";

    private const string ShotFill =
        "tight product close-up, the piece filling the frame behind only a slim even margin — the marketplace listing standard";

    private const string ShotAiry =
        "wide editorial shot, the piece small against generous negative space";

    // Google lists camera control among its four best practices and the prompt carried none of it. This is the
    // real studio spec for a piece this size: a short macro stopped down far enough to hold the whole piece sharp,
    // on a tripod, lit through a large diffuser. Craft, not scene content — so it is code-owned and constant.
    private const string CameraClause =
        "Shoot it on a 100mm macro lens at f/8 on a tripod, holding the whole piece sharp from front to back.";

    private const string LightingClause =
        "Light it with a professional jewelry lighting setup — a large diffused softbox key with soft fill and controlled speculars — that preserves the true metal colour.";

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
        var angleClause = angle == AngleFreedom.Subtle ? AngleSubtle : AngleAnchored;
        var surfaceClause = brief.Direction.Surface switch
        {
            SurfaceMode.Seamless => SeamlessSurface,
            SurfaceMode.ConceptLed => ConceptLedSurface,
            _ => GroundedSurface,
        };
        var shotClause = brief.Direction.Scale switch
        {
            SubjectScale.Fill => ShotFill,
            SubjectScale.Airy => ShotAiry,
            _ => ShotBalanced,
        };
        var userClause = string.IsNullOrWhiteSpace(user) ? "" : $" Incorporate the jeweler's direction: {user!.Trim()}.";

        // Google's photorealistic template — "[shot type] of [subject] in [setting]. [light]. Shot from [camera
        // angle] with [lens]" — assembled as continuous prose. The six plan axes used to be emitted as labelled
        // fragments ("Scene: X. Composition: Y. Lighting: Z."), which is the exact anti-pattern the guide opens
        // with: "a simple list of keywords won't cut it; you need to describe the scene narratively". Same six
        // values, same order of importance — only the grammar changed, so the planner contract is untouched.
        // Aspect ratio is deliberately absent: every edit profile — both vendors' — sends it on the model's own
        // `aspect_ratio` request field, which is the documented channel for it, so repeating it here is noise.
        return $"Using the provided photograph of the jewelry piece, restage it as a photorealistic {shotClause}, for a premium jewelry campaign. "
            + $"The setting is {brief.Direction.Sentence}. "
            + $"The scene is {p.Concept}, staged on {p.Surface}, framed {p.Composition}, in a palette of {p.ColorRelation}, styled with {p.PropApproach}, lit by {p.Lighting}. "
            + $"{SceneStyling} {surfaceClause} {LightingClause} "
            + $"{angleClause} {CameraClause} {Reframe}{userClause}";
    }

    // The identity/protection layer, kept as its own string rather than inlined into the scene prose — so the
    // model can weigh it as instruction rather than scenery (a higher-priority channel, NOT a guarantee).
    // HOW that separation is realized is the provider's business and it differs by vendor: fal has a real
    // `system_prompt` field, while kie exposes no system channel on any edit model, so KiePrompt.Merge folds
    // this text into the single prompt IDENTITY FIRST — the creative half is what gets trimmed at the char cap,
    // never the lock. Emitting it separately here is what lets both shapes exist without the composer knowing.
    // The metal-colour lock sits between identity and the end guard; it collapses to nothing (via the Where
    // filter) for Unknown/Other colours, so no double space leaks into the joined prompt.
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
