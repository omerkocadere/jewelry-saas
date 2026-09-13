using KuyumSmart.Application.AiStudio.Studio.Rendering;
using KuyumSmart.Application.Common.Interfaces.AiStudio;
using KuyumSmart.Domain.AiStudio.Studio;
using KuyumSmart.Domain.AiStudio.Studio.Directions;

namespace KuyumSmart.Infrastructure.Services.AiStudio;

/// <summary>Deterministic set-level "art director" (playbook §5.4): turns the planner's per-variation
/// <see cref="CreativeScenePlan"/>s and the direction's code-owned modes into one prompt per variation. The
/// identity/protection layer goes out on the separate <see cref="RenderVariation.SystemPrompt"/> channel so the
/// planner's words never share a sentence with a lock.
/// <para>
/// The prompt is built so that no two sentences can disagree, because every variable has exactly ONE owner:
/// props, surface material, palette and the shape of the light belong to the plan; grounding belongs to
/// <see cref="SurfaceMode"/>; how much of the frame the piece fills belongs to <see cref="SubjectScale"/>; the
/// viewpoint (in the opener) and the lens and white balance (in the camera clause) belong to this class. A defect is fixed by rewriting its owner's
/// sentence — never by adding a second sentence about the same variable, which is how the old prompt came to
/// order "props belong in frame" beside "styled with no props", and "keep the original perspective" beside
/// "compose the frame fresh".
/// </para>
/// </summary>
public sealed class DirectionComposer : ISceneComposer
{
    public IReadOnlyList<RenderVariation> Compose(CreativeBrief brief)
    {
        var direction = brief.UserDirection is { Length: > 0 } d ? JewelryIdentityRules.NormalizeDirection(d) : null;
        if (string.IsNullOrWhiteSpace(direction)) direction = null;
        direction ??= brief.Reproduce?.UserDirection; // reproduce carries the source's free-text when the new job has none
        var count = Math.Clamp(brief.VariationCount, 1, brief.Plans.Count);
        // Identity/protection reads only the detected type and metal colour, which are the same for every
        // variation — built once, outside the loop.
        var system = BuildSystemPrompt(brief.JewelryType, brief.MetalColour, brief.HasSceneReference);

        var list = new List<RenderVariation>(count);
        for (var i = 0; i < count; i++)
        {
            // A legacy recipe stored before plans existed round-trips with Plan = null and draws the fresh plan.
            var plan = brief.Reproduce?.Plan ?? brief.Plans[i];
            var prompt = BuildPrompt(brief, plan, direction);
            var seed = JewelryIdentityRules.StableSeed($"{brief.JobId}:{i}");
            var recipe = new RenderRecipe(brief.Direction.Key, plan, direction);
            list.Add(new RenderVariation(prompt, system, seed, recipe.ToJson()));
        }
        return list;
    }

    public RenderVariation ComposeEdit(EditBrief brief)
    {
        var prompt =
            $"Edit the provided image: {brief.Instruction.Trim()}. "
            + "Change nothing else — keep the existing scene, lighting and composition exactly.";
        // Edits never re-run vision (no colour to lock) and never carry a set reference — an edit changes one
        // thing about an image that already exists.
        var system = BuildSystemPrompt(brief.JewelryType, MetalColour.Unknown, hasSceneReference: false);
        var seed = JewelryIdentityRules.StableSeed($"edit:{brief.JobId}");
        // The look is unchanged by an edit, so its recipe passes through verbatim.
        return new RenderVariation(prompt, system, seed, brief.RecipeJson);
    }

    // Every clause is one unbroken literal: a wrapped literal would smuggle a newline into the prompt.

    // ── Opener: what is taken from the photograph ─────────────────────────────────────────────────────────
    //
    // The source is the jeweler's counter photo, and the piece in it sits in a stand, on a bust or card, or in a
    // hand. Both models see that staging, and both carried it into the render — a white packshot came back with
    // the stand's beige floor under it, a marble scene with the stand remade as a cream cushion the ring leaned
    // on (playbook §2). So the opener says what to REMOVE, in Google's own edit template ("Using the provided
    // image of [subject], please remove [element]"), and names no object: "whatever it was displayed on or held
    // by" covers a ring stand, a necklace bust and a hand alike, and a named noun is one the image model may put
    // back into the scene.
    //
    // The verb is "photograph", never "restage": restaging is an order to re-render the subject, and the piece
    // came back redrawn as a stock catalogue ring. The piece is DESCRIBED, not merely pointed at, so the model
    // has something to check its output against.
    //
    // The viewpoint is part of the task, so it is stated in the task's own sentence, first — held for every
    // variation. The jeweler chose the angle when taking the photograph and the in-app guide promises it
    // survives; a single photograph also does not show the other side, so any re-angle forces the model to
    // invent geometry. Framing is a different variable: where the piece sits in the frame belongs to the shot
    // type and the plan's composition axis, which is why nothing here mentions the photograph's crop.
    //
    // {0} is the piece description, {1} the shot type.
    private const string SingleImageOpener =
        "Using the provided photograph of {0}, remove whatever the piece was displayed on or held by and the background behind it, then photograph the piece alone from that photograph's own viewpoint — the same side facing the lens, at the same tilt — as a photorealistic {1}, for a premium jewelry campaign. ";

    // With a set reference the request carries two images, and Gemini has no field for an image's role, so the
    // prose is the only thing that binds "first" and "second" to them. The preservation sentence sits here as
    // well as on the system channel: it has to be adjacent to the composite instruction to hold (measured — the
    // scene reproduced and the ring came back redrawn without it), and on kie the system channel is only a
    // prepended block.
    private const string SceneReferenceOpener =
        "Take {0} from the first image, without whatever it was displayed on or held by there, and photograph it from that image's own viewpoint — the same side facing the lens, at the same tilt — in the setting shown in the second image, as a photorealistic {1}, for a premium jewelry campaign. "
        + "Rebuild that setting's surface, props, palette, lighting and mood around the piece, and read the scene description below as a caption of that second photograph rather than a scene to invent. "
        + "Ensure the piece's own design, proportions, metal colours, stone count and stone layout remain completely unchanged. ";

    // ── Shot type: how much of the frame the piece fills (SubjectScale) ───────────────────────────────────
    //
    // Named the way a photographer names a shot. A numeric ratio is not in an image model's vocabulary — "one
    // third of the frame's long edge" came back at ~50% every time. Size only: a named listing standard here
    // summoned that standard's canonical front view and overrode the photograph's viewpoint.
    //
    // Fill owns the WHOLE framing, placement included — a listing shot is centred by definition — so for a Fill
    // direction the plan's `composition` is not sent at all. Planner rule 5 keeps size out of that axis for scene
    // directions, but on the packshot there is nothing else for the planner to vary: 3 of 4 packshot plans still
    // named margins after the rule ("off-center with generous white space") beside this clause's order.
    private const string ShotBalanced =
        "medium-wide product shot, the piece unmistakably the subject with clear even margin on every side, the scene and its open space breathing around it";

    private const string ShotFill =
        "tight product close-up, the piece centred and filling the frame behind only a slim even margin";

    private const string ShotAiry =
        "wide editorial shot, the piece small against generous negative space";

    // ── Placement: how the piece meets the scene (SurfaceMode), and at what size ──────────────────────────
    //
    // Three mutually exclusive clauses, so no prompt can order and forbid a contact shadow at once. Each also
    // carries the piece's real-world size: scale is the most frequent jewelry-render failure (FormaNova: 27% of
    // coded requests), and a ring sized to the prop beside it reads as a toy.
    //
    // Seamless keeps a faint shadow on purpose. A piece with no shadow and no reflection at all is the signature
    // of a 3D render, and that is exactly how the packshot came back while this clause ordered both away. "Evenly
    // white from edge to edge" is what stops a floor line with a grey fall-off from appearing under it.
    private const string GroundedPlacement =
        "The piece sits at its true real-world size in natural contact with whatever it rests on in this scene, with a soft contact shadow where they meet and only the reflections its surroundings would produce.";

    private const string SeamlessPlacement =
        "The piece rests at its true real-world size on a seamless pure-white background that stays evenly white from edge to edge, with only a faint soft shadow directly beneath it.";

    private const string ConceptLedPlacement =
        "The piece sits at its true real-world size wherever the concept places it — resting with a soft contact shadow, or deliberately suspended when that is the idea — with only the reflections its surroundings would produce.";

    // ── Camera: lens and white balance — craft, not scene content ─────────────────────────────────────────
    //
    // Light SHAPE is the plan's `lighting` axis, stated once in the scene sentence. White balance is the one
    // lighting fact kept here, because it serves identity rather than mood: a mixed balance shifts the metal's
    // hue, the "too orange / washed-out gold" failure the playbook rates 13/22.
    private const string CameraClause =
        "Shoot it on a 100mm macro lens at f/8 on a tripod, under one consistent white balance, so the whole piece stays sharp and its metal keeps its true colour.";

    private static string BuildPrompt(CreativeBrief brief, CreativeScenePlan p, string? user)
    {
        var shot = brief.Direction.Scale switch
        {
            SubjectScale.Fill => ShotFill,
            SubjectScale.Airy => ShotAiry,
            _ => ShotBalanced,
        };
        var placement = brief.Direction.Surface switch
        {
            SurfaceMode.Seamless => SeamlessPlacement,
            SurfaceMode.ConceptLed => ConceptLedPlacement,
            _ => GroundedPlacement,
        };
        // The branch is on the IMAGE being attached, never on "is this a reproduce": a reproduce whose reference
        // could not be presigned must not be told to look at a photograph the request does not carry.
        var opener = string.Format(
            System.Globalization.CultureInfo.InvariantCulture,
            brief.HasSceneReference ? SceneReferenceOpener : SingleImageOpener,
            JewelryIdentityRules.PieceDescription(brief.JewelryType, brief.MetalColour),
            shot
        );
        var userClause = string.IsNullOrWhiteSpace(user) ? "" : $" Incorporate the jeweler's direction: {user.Trim()}.";
        var framing = brief.Direction.Scale == SubjectScale.Fill ? "" : $", framed {p.Composition}";

        // Google's photorealistic template as continuous prose — "a simple list of keywords won't cut it". Aspect
        // ratio is absent on purpose: every edit profile sends it on the model's own `aspect_ratio` field.
        return opener
            + $"The setting is {brief.Direction.Sentence}. "
            + $"The scene is {p.Concept}, staged on {p.Surface}{framing}, in a palette of {p.ColorRelation}, styled with {p.PropApproach}, lit by {p.Lighting}. "
            + $"{placement} {CameraClause}{userClause}";
    }

    // The identity/protection layer, kept apart from the scene prose so the model weighs it as instruction rather
    // than scenery. How that separation travels is the provider's business: fal has a real `system_prompt` field,
    // kie has none, so KiePrompt.Merge folds this in IDENTITY FIRST and trims the creative half at the cap. The
    // metal-colour lock collapses to nothing for Unknown/Other colours, filtered out so no double space leaks.
    private static string BuildSystemPrompt(JewelryType type, MetalColour colour, bool hasSceneReference)
    {
        var parts = new[]
        {
            // Leads, and only with a set reference attached: every rule after it says "the jewelry", and with two
            // images that phrase needs a referent first. Leading also survives kie's tail-trimming merge.
            hasSceneReference ? JewelryIdentityRules.SceneReferenceGuard : string.Empty,
            JewelryIdentityRules.IdentityLock(type),
            JewelryIdentityRules.MetalColourLock(colour),
            JewelryIdentityRules.EndGuard,
        };
        return string.Join(" ", parts.Where(p => !string.IsNullOrEmpty(p)));
    }
}
