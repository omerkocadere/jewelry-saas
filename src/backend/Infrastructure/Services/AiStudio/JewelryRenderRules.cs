using System.Globalization;
using KuyumSmart.Application.AiStudio.Studio.Rendering;
using KuyumSmart.Domain.AiStudio.Studio;

namespace KuyumSmart.Infrastructure.Services.AiStudio;

/// <summary>
/// The shared jewelry-photography knowledge base used by every <see cref="ISceneComposer"/> (the template
/// composer today, an LLM composer later). It owns the non-negotiable product-fidelity guardrails, user-direction
/// normalization, metal-aware lighting guidance, the variety dimension pools, seasonal flavors and channel/role
/// composition hints. Keeping this here (not inside one composer) guarantees an LLM composer honors the same
/// guardrails — they are appended to every prompt regardless of who built it, and are the actual language-agnostic
/// safety boundary (no people, no altered product, no baked-in text), not any input-word filter.
/// </summary>
public static class JewelryRenderRules
{
    /// <summary>
    /// Hard, non-negotiable rules appended to EVERY prompt LAST, so a (sanitized) user direction can never
    /// override them. Encodes product-identity preservation and the no-people value (stated neutrally — no
    /// rationale ever surfaced to the user).
    /// </summary>
    public const string Guardrails =
        "Strict rules: keep the exact product identity — do not change the metal tone, stone colour, stone count, "
        + "stone layout, proportions, thickness or form; do not add or remove any product detail. "
        + "No people, no hands, no body parts, no mannequins. No added text, letters, logos or watermarks. "
        + "Photorealistic professional jewelry product photography, soft diffused light, controlled specular "
        + "highlights, softened (not erased) reflections; the product is the sharp, dominant hero.";

    // ─── Variety dimension pools (jewelry-grounded; sampled deterministically per variation) ──────
    private static readonly string[] LightDirections =
    [
        "soft light from the upper left",
        "soft even top-down light",
        "a gentle side rim light",
        "soft diffused frontal light",
    ];

    private static readonly string[] DepthOfField =
    [
        "shallow depth of field with a softly blurred background",
        "edge-to-edge sharp focus",
        "a moderate depth of field with gentle falloff",
    ];

    private static readonly string[] Palettes =
    [
        "a tonal, harmonious colour palette",
        "a soft complementary accent palette",
        "an analogous palette",
        "a clean neutral palette",
        "a refined high-contrast palette",
    ];

    private static readonly string[] SurfaceTones =
    [
        "a slightly lighter tone",
        "a slightly deeper tone",
        "a smooth polished finish",
        "a subtly textured finish",
    ];

    // Mostly "no effect" so variations stay tasteful; the accents appear only occasionally via sampling.
    private static readonly string[] Effects =
    [
        "no special effect, clean and timeless",
        "no special effect, clean and timeless",
        "a subtle prismatic light glint on the gemstones",
        "a faint, soft light beam across the scene",
    ];

    /// <summary>Deterministically picks an item from a pool using a per-variation seed and a dimension salt,
    /// so each dimension varies independently yet reproducibly.</summary>
    public static string Pick(string[] pool, int seed, int salt) =>
        pool[(int)((uint)Mix(seed, salt) % (uint)pool.Length)];

    public static string LightDirection(int seed) => Pick(LightDirections, seed, 1);

    public static string Depth(int seed) => Pick(DepthOfField, seed, 2);

    public static string Palette(int seed) => Pick(Palettes, seed, 3);

    public static string SurfaceTone(int seed) => Pick(SurfaceTones, seed, 4);

    public static string Effect(int seed) => Pick(Effects, seed, 5);

    /// <summary>
    /// Metal-aware lighting guidance. We rarely know the product's metal up front, and we don't need to: the
    /// edit model receives the cleaned product image, so it can see whether the piece is gold or white metal.
    /// When a catalog metal tone IS known we state it explicitly; otherwise we instruct the model to match the
    /// lighting to the metal it sees. We never force a fixed temperature from a guess (that would mismatch, e.g.,
    /// a gold ring rendered under cool light).
    /// </summary>
    public static string MetalGuidance(string? metalTone)
    {
        var tone = metalTone?.ToLower(CultureInfo.InvariantCulture) ?? string.Empty;

        var warm =
            tone.Contains("yellow")
            || tone.Contains("rose")
            || tone.Contains("gold")
            || tone.Contains("altın")
            || tone.Contains("sarı")
            || tone.Contains("bronz");
        var cool =
            tone.Contains("white")
            || tone.Contains("silver")
            || tone.Contains("platin")
            || tone.Contains("gümüş")
            || tone.Contains("beyaz")
            || tone.Contains("çelik")
            || tone.Contains("diamond")
            || tone.Contains("pırlanta");

        if (warm)
            return "use warm lighting (around 3000K) with warm-toned surfaces to flatter the warm metal, keeping its true colour";
        if (cool)
            return "use cool, clean lighting (above 5500K) with cool or dark surfaces so the metal and stones sparkle, keeping the true metal colour";
        // Unknown metal: the model sees the real product — let it match the lighting to the actual metal.
        return "match the lighting temperature and complementary surface tones to the product's actual metal — warm light for gold, cool clean light for diamonds, silver and white metals — always preserving the product's true metal colour";
    }

    /// <summary>Seasonal sub-theme flavour for the "Campaign / Special Day" preset. Null/GeneralGift → neutral.</summary>
    public static string SeasonalFlavor(SeasonalTheme? theme) =>
        theme switch
        {
            SeasonalTheme.Religious => "elegant festive gift styling with subtle warm celebratory accents",
            SeasonalTheme.Bridal => "soft romantic bridal styling with delicate light tones",
            SeasonalTheme.Winter => "a cozy winter / new-year mood with gentle sparkle",
            SeasonalTheme.Valentines => "a warm romantic mood with subtle soft red accents",
            SeasonalTheme.MothersDay => "a soft, tender, floral-warm mood",
            SeasonalTheme.Autumn => "warm golden autumn tones",
            _ => "a tasteful premium gift mood with subtle understated styling and no specific holiday motifs",
        };

    /// <summary>
    /// The opening sentence of a variation's prompt: it states the framing's actual camera angle, so a pinned
    /// FlatLay reads as "overhead" and a pinned Floating reads as "floating". This is what makes an Auto 4-up a
    /// genuinely varied set (hero ¾ + overhead flat-lay + macro + floating editorial) rather than four
    /// near-duplicates that differ only in sampled lighting/palette. Pairs with <see cref="CompositionFor"/>,
    /// which places the product in the frame to match the same angle.
    /// </summary>
    public static string FramingOpener(JewelryFraming framing) =>
        framing switch
        {
            JewelryFraming.Hero => "a clean, faithful hero shot of the jewelry at a flattering three-quarter angle",
            JewelryFraming.Macro => "an extreme macro close-up of the jewelry's finest detail",
            JewelryFraming.FlatLay =>
                "a styled flat-lay of the jewelry shot from directly overhead, the piece the clear hero",
            JewelryFraming.Floating =>
                "a dramatic luxury editorial shot of the jewelry floating in mid-air with a soft, elegant drop shadow",
            _ => throw new ArgumentOutOfRangeException(nameof(framing), framing, "Unknown jewelry framing."),
        };

    /// <summary>Composition / negative-space hint reinforcing the framing's camera angle for the channel's aspect.
    /// Pairs with <see cref="FramingOpener"/>: the opener names the angle, this places the product in the frame for
    /// it (overhead for flat-lay, floating for editorial) — without it a pinned framing would only change the
    /// opening sentence while the composition still read as a generic eye-level scene.</summary>
    public static string CompositionFor(AiStudioChannel channel, JewelryFraming framing)
    {
        var composition = framing switch
        {
            JewelryFraming.Hero =>
                "centered composition, the product filling a generous part of the frame, minimal distractions",
            JewelryFraming.Macro =>
                "a tight macro crop on the most beautiful detail (stone facets, engraving or metalwork), shallow depth",
            JewelryFraming.FlatLay =>
                "an overhead top-down flat-lay composition with the piece styled on the surface and tasteful negative space",
            JewelryFraming.Floating =>
                "a dramatic off-centre composition with the product floating above the surface, a soft drop shadow and deep, elegant negative space",
            _ => throw new ArgumentOutOfRangeException(nameof(framing), framing, "Unknown jewelry framing."),
        };
        // Vertical channels need clean top negative space for captions/overlays.
        return channel is AiStudioChannel.StoryReels
            ? $"{composition}, arranged vertically with clean negative space at the top"
            : composition;
    }

    /// <summary>
    /// Channel-aware Auto priority: the order framings are assigned across variations when the jeweler leaves the
    /// shot type on Auto. The channel signals where the image will be used, which dictates the most valuable
    /// framing first — so a low variation count yields the right shot(s) for that surface:
    /// <list type="bullet">
    /// <item>Selling surfaces (Ecommerce/Website): the accurate hero is the money shot; on Ecommerce the detail
    /// macro comes next because jewelry sells on stone/craftsmanship close-ups.</item>
    /// <item>Social surfaces (InstagramFeed/StoryReels/Square): a styled or editorial frame stops the scroll, so
    /// it leads — but the safe hero is always still in the set as a fallback.</item>
    /// <item>Print (Magazine): the dramatic floating editorial is the whole point, so it leads.</item>
    /// </list>
    /// Hero is never dropped — it is the universal must-have; only its position shifts by channel.
    /// </summary>
    public static JewelryFraming[] FramingOrderFor(AiStudioChannel channel) =>
        channel switch
        {
            AiStudioChannel.Ecommerce =>
            [
                JewelryFraming.Hero,
                JewelryFraming.Macro,
                JewelryFraming.FlatLay,
                JewelryFraming.Floating,
            ],
            AiStudioChannel.Website =>
            [
                JewelryFraming.Hero,
                JewelryFraming.FlatLay,
                JewelryFraming.Macro,
                JewelryFraming.Floating,
            ],
            AiStudioChannel.InstagramFeed =>
            [
                JewelryFraming.FlatLay,
                JewelryFraming.Floating,
                JewelryFraming.Hero,
                JewelryFraming.Macro,
            ],
            AiStudioChannel.StoryReels =>
            [
                JewelryFraming.Floating,
                JewelryFraming.FlatLay,
                JewelryFraming.Hero,
                JewelryFraming.Macro,
            ],
            AiStudioChannel.Square =>
            [
                JewelryFraming.FlatLay,
                JewelryFraming.Hero,
                JewelryFraming.Floating,
                JewelryFraming.Macro,
            ],
            AiStudioChannel.Magazine =>
            [
                JewelryFraming.Floating,
                JewelryFraming.FlatLay,
                JewelryFraming.Macro,
                JewelryFraming.Hero,
            ],
            // Unknown channel → the balanced hero-first default (the previous channel-blind order).
            _ => [JewelryFraming.Hero, JewelryFraming.FlatLay, JewelryFraming.Macro, JewelryFraming.Floating],
        };

    /// <summary>
    /// Normalizes a free-text user direction for prompt injection: collapses every run of whitespace (so a
    /// multi-line direction stays one tidy clause and can't break the prompt's structure) and returns null when
    /// blank. Deliberately does NOT allow/deny-list words — that is an unwinnable cross-language game (a German or
    /// Chinese "add a model" would always slip a keyword filter). The actual, language-agnostic guarantee is the
    /// <see cref="Guardrails"/> appended LAST to every prompt (product stays faithful, no people, no added text)
    /// plus fal's provider-side <c>safety_tolerance</c> for content safety.
    /// </summary>
    public static string? NormalizeDirection(string? userDirection)
    {
        if (string.IsNullOrWhiteSpace(userDirection))
            return null;

        // Split on any whitespace (incl. newlines) and rejoin with single spaces — trims and collapses in one step.
        return string.Join(' ', userDirection.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
    }

    /// <summary>Stable, framework-independent FNV-1a hash of a key (process-stable, unlike string.GetHashCode).</summary>
    public static int StableSeed(string key)
    {
        const uint offsetBasis = 2166136261;
        const uint prime = 16777619;

        var hash = offsetBasis;
        foreach (var ch in key.ToLower(CultureInfo.InvariantCulture))
        {
            hash ^= ch;
            hash *= prime;
        }

        return (int)(hash & int.MaxValue);
    }

    /// <summary>Deterministic mixer so each variety dimension draws an independent value from the same seed.</summary>
    private static int Mix(int seed, int salt) => (int)(((uint)(seed * 31 + salt) * 2654435761) & int.MaxValue);
}
