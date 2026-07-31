using KuyumSmart.Application.AiStudio.Studio.Rendering;
using KuyumSmart.Domain.AiStudio.Studio;

namespace KuyumSmart.Infrastructure.Services.AiStudio;

/// <summary>The hard jewelry rules that back the composer's two-channel output (spec §2, Motor v2): the product
/// DESIGN lock and the closing geometry/no-people guard, both now emitted on the <c>system_prompt</c> channel
/// (see <c>DirectionComposer.BuildSystemPrompt</c>) rather than folded into the creative prompt. Locks the
/// product's identity (metal, stones, proportions, engraving, texture, construction) but NOT its lighting,
/// reflections or contact shadow — those are environmental and must adapt to the new scene, or the piece reads as
/// pasted-on. No camera/pose language, and no "freeze the pixels" clause (that was the 5-dice + pasted-on root
/// cause). The viewing-angle wording lives in the render path (DirectionComposer.BuildPrompt) as a code-owned
/// <see cref="AngleFreedom"/> clause, not here, so the "Different angle" edit action isn't fighting an angle
/// lock.</summary>
public static class JewelryIdentityRules
{
    public static string IdentityLock(JewelryType type)
    {
        var tail = type switch
        {
            JewelryType.Ring => "including the prong setting and the band's exact shape and thickness",
            JewelryType.Necklace => "including the chain links, clasp and pendant exactly",
            JewelryType.Earring => "keeping the pair identical to each other",
            JewelryType.Bracelet => "including the clasp and links exactly",
            JewelryType.Set => "keeping every piece's identity exact",
            _ => "including every construction detail exactly",
        };
        return "Keep the jewelry's design unchanged — preserve its exact metal colour, stone count and layout, "
            + $"proportions, engraving and texture, {tail}.";
    }

    /// <summary>The identity/protection guard for the <c>system_prompt</c> channel: no text/logos/people/hands,
    /// keep props secondary, don't redraw geometry. Direction-specific "avoid" negatives are deliberately NOT
    /// here — those stay in the main creative prompt, see <see cref="EndGuardMainPrompt"/>, so the system prompt
    /// stays direction-agnostic and reusable across every variation in a set.</summary>
    public static string EndGuard(JewelryType type) =>
        "Do not add text, letters, logos, watermarks, people or hands; keep every prop secondary, "
        + "never covering or cutting across the piece; do not redraw the piece's geometry.";

    /// <summary>The chosen direction's "avoid" negatives (e.g. "cheap plastic look") for the MAIN prompt — kept
    /// separate from <see cref="EndGuard"/> so the identity/protection system prompt never carries per-direction
    /// language. Empty when the direction has nothing to avoid.</summary>
    public static string EndGuardMainPrompt(string avoid) =>
        string.IsNullOrWhiteSpace(avoid) ? string.Empty : $"Avoid {avoid}.";

    /// <summary>Positive metal-colour anchor for the <c>system_prompt</c> channel: names the detected hue and
    /// forbids drifting to a neighbouring metal colour (the "yellow gold → copper" bug). Empty for
    /// <see cref="MetalColour.Unknown"/>/<see cref="MetalColour.Other"/> — those rely on IdentityLock's generic
    /// "preserve its exact metal colour".</summary>
    public static string MetalColourLock(MetalColour colour) => colour switch
    {
        MetalColour.YellowGold => "The piece is yellow gold — keep the metal a warm yellow-gold hue; do not shift it toward rose, copper, or white/silver.",
        MetalColour.WhiteGold => "The piece is a white/silver metal — keep it a neutral white-silver hue; do not add a yellow or rose tint.",
        MetalColour.RoseGold => "The piece is rose gold — keep its soft pink-rose hue; do not shift it toward yellow gold or copper.",
        MetalColour.TwoTone => "The piece mixes metal colours — keep each metal its original hue; do not merge or shift the tones.",
        _ => string.Empty,
    };

    public static int StableSeed(string value)
    {
        unchecked
        {
            const uint offset = 2166136261, prime = 16777619;
            var hash = offset;
            foreach (var c in value) hash = (hash ^ c) * prime;
            return (int)(hash & 0x7FFFFFFF);
        }
    }

    /// <summary>Whitespace-collapse a jeweler free-text instruction/direction (no keyword filtering — the
    /// identity lock + safety_tolerance are the real guard). Ported from the retired JewelryRenderRules.</summary>
    public static string NormalizeDirection(string value) =>
        string.Join(' ', value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
}
