using KuyumSmart.Domain.AiStudio.Studio;

namespace KuyumSmart.Infrastructure.Services.AiStudio;

/// <summary>The hard jewelry rules that back the composer's two-channel output (spec §2, Motor v2): the product
/// DESIGN lock and the closing geometry/no-people guard, both emitted as their own layer (see
/// <c>DirectionComposer.BuildSystemPrompt</c>) rather than folded into the creative prompt — whether that layer
/// then travels as a real system field or gets merged back in front of the prompt is the model profile's call,
/// and it differs by vendor. Locks the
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
    /// keep props secondary, don't redraw geometry. These are the few negatives worth their cost — they name
    /// failures no positive phrasing can express ("do not redraw the geometry"). Per-direction avoid lists do
    /// NOT belong on any image-model channel: Google's Nano Banana guidance is "describe what you want, not
    /// what you don't want", and the model has no negative vector, so a trailing "Avoid ribbons, bows, gift
    /// wrap" put those nouns INTO the scene — the exact ribbons gift-box kept rendering. The avoid list binds
    /// one layer earlier instead, in the planner's user instruction, which plans a scene without them.
    /// Type-independent by design: every one of these failures (text, hands, a prop across the piece, redrawn
    /// geometry) reads the same on a ring as on a necklace — the type-specific half of the lock is
    /// <see cref="IdentityLock"/>'s tail clause, and that is the only place a jewelry type belongs.</summary>
    public const string EndGuard =
        "Do not add text, letters, logos, watermarks, people or hands; keep every prop secondary, "
        + "never covering or cutting across the piece; do not redraw the piece's geometry.";

    /// <summary>Leads the system channel — ahead of even <see cref="IdentityLock"/> — whenever the render call
    /// carries a second image as a set reference ("generate in this style"). Every other rule on this channel
    /// says "the jewelry", and with two images in the request that phrase has two referents; this names the one
    /// it means before anything can act on it. It also answers the failure the second image introduces and
    /// nothing else guards: the reference render contains a piece of jewelry too, so without this the model
    /// stages that one, or a blend of both. Measured — three reproductions of one bracelet's scene came back
    /// with the customer's ring redrawn in three different metal colours.</summary>
    public const string SceneReferenceGuard =
        "Take the jewelry only from the first image. The second image is a reference for the SET around it — "
        + "rebuild that setting, never the jewelry standing in it. Exactly one piece appears in the result, and "
        + "it is the piece from the first image.";

    /// <summary>A short noun phrase for the piece, from what vision detected — "a two-tone ring", "a yellow-gold
    /// bracelet", or the type-neutral fallback when neither is known.
    /// <para>Exists for the multi-image prompt only. Google's high-fidelity template does not say "the first
    /// image"; it says "the first image OF THE WOMAN WITH BROWN HAIR, BLUE EYES, AND A NEUTRAL EXPRESSION" —
    /// naming what is in the image is what gives the model something to check its output against. With one image
    /// there is nothing to disambiguate and the normal prompt says "the provided photograph" as before.</para></summary>
    public static string PieceDescription(JewelryType type, MetalColour colour)
    {
        var noun = type switch
        {
            JewelryType.Ring => "ring",
            JewelryType.Necklace => "necklace",
            JewelryType.Earring => "pair of earrings",
            JewelryType.Bracelet => "bracelet",
            JewelryType.Set => "jewelry set",
            _ => "jewelry piece",
        };
        // Only the DETECTED hue is named. TwoTone deliberately stays "two-tone" rather than guessing which two:
        // vision reports that the metals differ, not which they are, and inventing "rose-and-white" here would
        // hand the model a specific wrong answer where a vaguer true one costs nothing.
        var hue = colour switch
        {
            MetalColour.YellowGold => "yellow-gold ",
            MetalColour.WhiteGold => "white-gold ",
            MetalColour.RoseGold => "rose-gold ",
            MetalColour.TwoTone => "two-tone ",
            _ => string.Empty,
        };
        return $"a {hue}{noun}";
    }

    /// <summary>Positive metal-colour anchor for the <c>system_prompt</c> channel: names the detected hue and
    /// forbids drifting to a neighbouring metal colour (the "yellow gold → copper" bug). Empty for
    /// <see cref="MetalColour.Unknown"/>/<see cref="MetalColour.Other"/> — those rely on IdentityLock's generic
    /// "preserve its exact metal colour".</summary>
    public static string MetalColourLock(MetalColour colour) => colour switch
    {
        MetalColour.YellowGold => "The piece is yellow gold — keep the metal a warm yellow-gold hue; do not shift it toward rose, copper, or white/silver.",
        MetalColour.WhiteGold => "The piece is a white/silver metal — keep it a neutral white-silver hue; do not add a yellow or rose tint.",
        MetalColour.RoseGold => "The piece is rose gold — keep its soft pink-rose hue; do not shift it toward yellow gold or copper.",
        // Purely positive, and deliberately unlike its three neighbours. Measured on assets 346/347 (editorial,
        // 2026-08-17): vision detected the piece correctly and THIS lock is the one that fired, so the tri-colour
        // bracelet still came back with its yellow and rose collapsed into one warm tone while the silver held.
        // The wording was "do not merge or shift the tones" — which hands the model the two verbs it must not
        // act on, the same trap the packshot sentence was rewritten to escape ("no pedestal, no table" seeded
        // both, because there is no negative vector and the nouns are simply read). Merging is also the EASY
        // failure here: yellow and rose are neighbouring warm hues, so a warm scene pulls them together first —
        // exactly the observed pattern. So the order names the outcome wanted instead, and anchors it to the one
        // reference the model actually holds: the source photograph.
        MetalColour.TwoTone => "The piece is made of more than one metal colour — render each of them in its own distinct hue exactly as it appears in the photograph, keeping the contrast between the tones as clear in the result as it is there.",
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
