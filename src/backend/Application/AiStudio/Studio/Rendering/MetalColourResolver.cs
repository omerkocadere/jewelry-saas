using System.Collections.Frozen;
using KuyumSmart.Domain.AiStudio.Studio;

namespace KuyumSmart.Application.AiStudio.Studio.Rendering;

/// <summary>Maps the planner's wire label (the JSON schema's <c>metalColour</c> enum string) to the
/// domain <see cref="MetalColour"/>. Any unrecognised or missing value degrades to
/// <see cref="MetalColour.Unknown"/> so a bad model response never blocks a render. Mirrors
/// <see cref="JewelryTypeResolver"/> in intent and structure.</summary>
public static class MetalColourResolver
{
    // One list drives both the JSON-schema `enum` the model is constrained to (via CreativePlannerContract) and
    // the parser below. Drift here is worse than silent: an unparsed colour resolves to Unknown, and Unknown
    // drops the metal-hue lock out of the system prompt entirely — a fidelity regression with no error anywhere.
    // "unknown" is deliberately absent: the model must commit to a reading or say "other".
    private static readonly (string Label, MetalColour Colour)[] PlannerVocabulary =
    [
        ("yellow gold", MetalColour.YellowGold),
        ("white gold", MetalColour.WhiteGold),
        ("rose gold", MetalColour.RoseGold),
        ("two-tone", MetalColour.TwoTone),
        ("other", MetalColour.Other),
    ];

    /// <summary>The exact <c>metalColour</c> label set the model may emit — fed straight into both providers'
    /// JSON schema. Order is preserved so the schema is byte-stable across restarts.</summary>
    public static readonly string[] PlannerLabels = [.. PlannerVocabulary.Select(v => v.Label)];

    private static readonly FrozenDictionary<string, MetalColour> ByPlannerLabel = PlannerVocabulary.ToFrozenDictionary(
        v => v.Label,
        v => v.Colour,
        StringComparer.OrdinalIgnoreCase
    );

    public static MetalColour FromPlannerLabel(string? label) =>
        label is not null && ByPlannerLabel.TryGetValue(label.Trim(), out var colour) ? colour : MetalColour.Unknown;
}
