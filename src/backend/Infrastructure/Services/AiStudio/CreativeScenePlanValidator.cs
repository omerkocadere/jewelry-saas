using KuyumSmart.Application.AiStudio.Studio.Rendering;

namespace KuyumSmart.Infrastructure.Services.AiStudio;

/// <summary>Guards the LLM-produced plan before it reaches prompt assembly. The planner is instructed to stay in
/// the creative layer, but instructions are not a boundary — so code validates: no blank/over-long fields, and no
/// tokens that would smuggle an angle command, a person, or an identity override into the scene layer. A rejected
/// plan degrades to the deterministic fallback (never a broken render).</summary>
public static class CreativeScenePlanValidator
{
    // Fields are meant to be SHORT phrases (the planner's system prompt caps them at ~100 chars). 160 is a
    // safety net with headroom: it rejects a runaway paragraph (which would bloat the image prompt past the
    // 2000-char ComposedPrompt column) while never rejecting a compliant few-word phrase.
    private const int MaxFieldLength = 160;

    // We police only what the plan (the creative/scene layer) must NEVER contain:
    //   • a person/hand wearing the piece — the product is shot ALONE; a drawn hand/model ruins it;
    //   • an identity/instruction override ("ignore"/"disregard").
    // We deliberately DO NOT police camera-angle words anymore. Angle is handled two ways that don't need a word
    // blocklist: (a) the planner's system-prompt rule tells it to describe scene/light/composition, not the
    // product's camera angle; (b) the image model's prompt holds the photograph's own viewpoint for every
    // variation, in its opening sentence (DirectionComposer). An angle blocklist over-blocked legitimate photography language — "overhead"
    // (top light), "top-down"/"flat lay" (a standard jewelry composition), "from behind" (backlight) — which
    // rejected genuinely good LLM plans wholesale. Trust the AI + the image-model anchor, not word-policing.
    private static readonly string[] ForbiddenTokens =
    [
        "model wearing", "on a finger", "on a hand", "worn by", "human hand", "hand model",
        "ignore", "disregard",
    ];

    // The axis names the rejection messages quote — read from the schema the planner was handed, so a renamed or
    // added axis can never leave the diagnostics naming a field the model was never asked for.
    private static string[] FieldNames => CreativePlannerContract.PlanFields;

    public static bool TryAccept(CreativeScenePlan plan, out CreativeScenePlan sanitized) =>
        TryAccept(plan, out sanitized, out _);

    /// <summary>As <see cref="TryAccept(CreativeScenePlan, out CreativeScenePlan)"/>, but also reports WHY a plan
    /// was rejected (field + rule + the offending value) — used by the diagnostic throw path so a failing planner
    /// says exactly what the model produced wrong, instead of a bare "0 passed validation".</summary>
    public static bool TryAccept(CreativeScenePlan plan, out CreativeScenePlan sanitized, out string? rejection)
    {
        var fields = new[] { plan.Concept, plan.Surface, plan.Composition, plan.Lighting, plan.ColorRelation, plan.PropApproach };
        var cleaned = new string[fields.Length];
        for (var i = 0; i < fields.Length; i++)
        {
            // LLM JSON can omit a field: System.Text.Json fills it with null despite the NRT annotation.
            // A null field is an invalid plan — reject, never crash on the Split(...) call below.
            if (fields[i] is null)
            {
                sanitized = default!;
                rejection = $"'{FieldNames[i]}' is null";
                return false;
            }
            var value = string.Join(' ', fields[i].Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
            if (value.Length == 0)
            {
                sanitized = default!;
                rejection = $"'{FieldNames[i]}' is blank";
                return false;
            }
            if (value.Length > MaxFieldLength)
            {
                sanitized = default!;
                rejection = $"'{FieldNames[i]}' is {value.Length} chars (max {MaxFieldLength}): \"{value}\"";
                return false;
            }
            var bad = ForbiddenTokens.FirstOrDefault(t => value.Contains(t, StringComparison.OrdinalIgnoreCase));
            if (bad is not null)
            {
                sanitized = default!;
                rejection = $"'{FieldNames[i]}' contains forbidden token \"{bad}\": \"{value}\"";
                return false;
            }
            cleaned[i] = value;
        }
        sanitized = new CreativeScenePlan(cleaned[0], cleaned[1], cleaned[2], cleaned[3], cleaned[4], cleaned[5]);
        rejection = null;
        return true;
    }
}
