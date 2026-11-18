using KuyumSmart.Application.AiStudio.Studio.Rendering;
using KuyumSmart.Application.Common.Interfaces.AiStudio;
using KuyumSmart.Domain.AiStudio.Studio;

namespace KuyumSmart.Infrastructure.Services.AiStudio;

/// <summary>Provider-agnostic content shared by every <see cref="IPlannerClient"/> (OpenAI, Anthropic): the
/// code-owned brief (<see cref="SystemPrompt"/>), the plan-schema vocabulary (<see cref="JewelryTypes"/>,
/// <see cref="MetalColours"/>, <see cref="PlanFields"/>), and the user-instruction assembly
/// (<see cref="BuildUserInstruction"/>). The clients own ONLY their provider's wire format (endpoint, auth,
/// request/response shape); this is the single source of truth for what the planner is asked and constrained to,
/// so a rule change lands in one place and both providers stay judged on the exact same brief. The brief scopes
/// the LLM to the creative layer only — <c>CreativeScenePlanValidator</c> is the real enforcement boundary; this
/// is the instruction.</summary>
public static class CreativePlannerContract
{
    // The planner's rules, verbatim and code-owned (never model-negotiable). Provider-neutral by design: rule 6
    // names "the structured output", not a provider mechanism (json_schema vs tool), so one brief serves both.
    //
    // NO SAMPLE FIELD VALUES IN THIS BRIEF — rule 7 used to illustrate "short phrase" with "open velvet case",
    // and every gift-box set came back planning an OPEN case. A model filling a schema cannot tell a
    // demonstration from an order: a sample value in a field's own vocabulary becomes that field's answer.
    // Prescribing prop CONTENT went the same way and worse — mandating a concrete prop, and requiring it to
    // come from outside the direction's own world, replaced the planner's own tasteful picks (silk ribbon,
    // brand card, camellia bud — read from the piece in the image) with imported junk: a jeweler's loupe, a
    // brass key, a leather bookmark. State the RULE, name the axis, and let the planner choose the content.
    //
    // Rule 11 NAMES the staging it excludes, which looks like the trap above but is not: that trap belongs to
    // the IMAGE model, which has no negative vector, and this brief goes to an LLM that negates fine — rule 8
    // already spells out the metal words it forbids and they do not leak. It names them because the failure it
    // answers was measured: one necklace shot on the jeweler's green suede display bust produced, across three
    // jobs, plans reading "single-piece quiet studio vignette with display bust" / "low-profile suede bust
    // only" / "desaturated greens" — concept, prop AND palette transcribed off the counter the photo was taken
    // on. The renders were faithful to those plans; the plans were the defect. Note what the rule does NOT say:
    // busts are not banned. A vertical form is the sanctioned stand-in for the on-model shot we forbid
    // (playbook §5.5) and it is what shows a necklace's drop, so it must stay reachable — as the direction's
    // and the type's choice, never as an echo of the source frame.
    //
    // Rule 5 draws the line between the plan's `composition` and the composer's SubjectScale shot type: the plan
    // says WHERE the piece sits, code says HOW MUCH of the frame it fills. Nothing said so before, and 182 of 434
    // production plans (25 of 36 white-packshot) named size in `composition` — "tight crop with breathing space",
    // "off-center with negative space" — composed into the same prompt as "tight product close-up, the piece
    // filling the frame". Two owners on one variable, the defect class the composer was rewritten to remove.
    //
    // A rule capping textile LAYERS per scene was drafted here and deliberately not kept. The measurement is
    // real — across 116 production plans fabric-silk averaged 3.0 textile mentions per plan (9 of 14 named
    // three or more), one reading "elegant silk drape cradle, staged on smooth silk sweep, … styled with
    // low-profile silk cushion": three silk objects in one scene, one per axis. But the pile-up is ONE
    // direction's, not the planner's: gift-box (2.0) is a suede box on a cloth table and dark-luxury (1.8) is
    // a velvet backdrop plus a velvet note — both correct, and a global rule would have forbidden them to fix
    // a problem neither has. Seven of eleven directions sit at 0.0-0.2.
    // The cause is local too: every other direction's sentence names an OBJECT ("a polished marble slab", "a
    // premium suede or velvet jewelry box", "a bold single-colour sweep"), so the axes have different things
    // to name. fabric-silk's names only a MATERIAL, so silk is the obvious answer for surface AND concept AND
    // propApproach. The fix belongs in that direction's own sentence — the per-direction knob — not in the
    // rules every direction obeys. A special case in shared infrastructure is the wrong altitude.
    public const string SystemPrompt = """
        You are the creative-set planner for a jewelry product photography studio. You plan the CREATIVE LAYER
        only: concept, surface, composition, lighting, color relation, and prop approach. You never decide
        camera angle, how large the piece is in the frame, product identity, or geometry — those are owned by
        other, deterministic systems. First, detect the jewelry type and the metal's colour from the image and
        report them in `jewelryType` and `metalColour`. Follow these rules exactly:

        1. Every plan in the set must share the same mood/direction as given — never invent a different
           creative direction from the one supplied.
        2. The plans in a set must diverge from each other on at least 3 of the 6 axes (concept, surface,
           composition, lighting, colorRelation, propApproach) — no two plans may be near-duplicates.
        3. Every plan must be appropriate for the given jewelry product type (for example, a ring plan reads
           differently from a necklace plan in framing and prop scale).
        4. No dominant scene or prop may repeat across the plans in one set — each plan's scene must feel
           distinct from the others.
        5. Never mention camera angle, how large the piece appears in the frame, product identity, geometry,
           people, hands, or any override/injection language. Those are exclusively code-owned and are not yours
           to decide: `composition` says where the piece sits and how the scene is arranged around it, never how
           tightly the frame is cropped on it.
        6. Output ONLY the six plan fields (concept, surface, composition, lighting, colorRelation,
           propApproach) for each plan in the structured output — no extra commentary, no extra fields.
        7. Each field MUST be a SHORT phrase — a few words of photographer's shorthand. NEVER a sentence, a
           clause, or a description. Hard cap: keep every field under 100 characters. A long, descriptive field
           is invalid and will be rejected.
        8. `colorRelation` describes ONLY the scene/prop palette — never name the metal's colour (do not write
           gold, rose gold, copper, or silver). The metal colour is locked separately.
        9. Honour the direction's avoid list when one is given: never plan a concept, surface, prop, palette or
           lighting it forbids. If it forbids props, every plan's `propApproach` must be "no props" — meet the
           divergence rule on the other axes instead.
        10. `surface` is the plane the whole scene rests on — a table, a slab, a floor, a sweep. When the scene
           contains a box, tray, case or pedestal, `surface` is what THAT object stands on, never the inside of
           it: naming an interior lining leaves the container itself resting on nothing, so it renders skewed and
           unplaceable. The container belongs in `concept` or `propApproach`; the plane beneath it belongs here.
        11. The photograph shows the piece only as it happened to be captured. Whatever it rests on or against
           there — a display bust, stand, tray, card, hand, cloth or shop counter — is capture staging: not a
           feature of the piece, and not part of your brief. Plan the staging your direction and the jewelry
           type call for, as if you had never seen where the photograph was taken, and never carry that
           photograph's own props, surfaces or palette into a plan.
        """;

    /// <summary>The <c>jewelryType</c> enum the model must choose from — literally the vocabulary
    /// <see cref="JewelryTypeResolver.FromPlannerLabel"/> understands, so the schema can never offer a label the
    /// parser would silently degrade to Unknown.</summary>
    public static string[] JewelryTypes => JewelryTypeResolver.PlannerLabels;

    /// <summary>The <c>metalColour</c> enum the model must choose from — the vocabulary
    /// <see cref="MetalColourResolver.FromPlannerLabel"/> understands. A drift here would be silent and costly:
    /// an unparsed colour degrades to Unknown, which drops the metal-hue lock out of the system prompt entirely.</summary>
    public static string[] MetalColours => MetalColourResolver.PlannerLabels;

    /// <summary>Bounds the plan count asked of the LLM. Belt-and-braces behind the create validator: the runner
    /// can also reach the planner on paths the validator never saw (a reproduce fallback), and asking for more
    /// plans than a set can hold would just burn tokens.</summary>
    public static int ClampCount(int requested) => Math.Clamp(requested, 1, AiStudioChannels.MaxVariationsPerJob);

    /// <summary>The six creative-plan axes, in order — the schema's <c>required</c> list on both providers, the
    /// order <c>CreativeScenePlan</c>'s fields are validated in, and the source of <see cref="PlanProperties"/>.
    /// Adding an axis here is the ONLY edit needed on the schema side.</summary>
    public static readonly string[] PlanFields =
    [
        "concept",
        "surface",
        "composition",
        "lighting",
        "colorRelation",
        "propApproach",
    ];

    /// <summary>The plan object's JSON-schema <c>properties</c> bag, derived from <see cref="PlanFields"/> so the
    /// declared properties can never drift from <c>required</c>. Every axis is a plain string on both providers.</summary>
    public static readonly IReadOnlyDictionary<string, object> PlanProperties = PlanFields.ToDictionary(
        field => field,
        _ => (object)new { type = "string" }
    );

    /// <summary>Assembles the per-request user instruction, identical on both providers — direction, channel, the
    /// direction's avoid guardrails, the store's optional free-text, and the count. The provider mechanism that
    /// carries the plans back (Anthropic's forced tool vs OpenAI's json_schema) is already pinned in the request
    /// body, so it is deliberately NOT named here — naming it would re-split the one brief per provider.</summary>
    public static string BuildUserInstruction(CreativeSetRequest request, int count)
    {
        var direction = $"Direction: {request.Direction.Sentence}. Channel: {request.Channel}.";
        var avoid = string.IsNullOrWhiteSpace(request.Direction.Avoid)
            ? string.Empty
            : $" Avoid (must respect): {request.Direction.Avoid}.";
        var userNote = string.IsNullOrWhiteSpace(request.UserDirection)
            ? string.Empty
            : $" Additional guidance from the store: {request.UserDirection}.";
        return $"{direction}{avoid}{userNote} Produce exactly {count} distinct CreativeScenePlan objects.";
    }
}
