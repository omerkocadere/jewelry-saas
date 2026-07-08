using System.Globalization;
using KuyumSmart.Domain.AiStudio.Studio;

namespace KuyumSmart.Infrastructure.Services.AiStudio;

/// <summary>
/// Shared jewelry-rendering knowledge base every <c>ISceneComposer</c> builds prompts from. Rebuilt from
/// AI-JEWELRY-IMAGE-PLAYBOOK.md's evidence base — every rule here carries its tag (photography consensus
/// n/22, or the vendor guide it comes from). Structure follows the vendor-aligned template (§5.4): verb+scene
/// → identity lock EARLY → type-aware placement → light+role composition → short "do not" repeat at the end
/// (Google/OpenAI/FLUX consensus). Variety comes from CONCRETE scene draws (palette/props/placement — §5.6),
/// never invisible adjectives; the seed is job-based so two jobs on the same preset diverge.
/// </summary>
public static class JewelryRenderRules
{
    // ─── Product vocabulary (type-aware wording, playbook §5.2) ─────────────────────────────────

    /// <summary>The noun the prompt calls the product — a typed noun anchors identity far better than "product".</summary>
    public static string TypeNoun(JewelryType type) =>
        type switch
        {
            JewelryType.Ring => "ring",
            JewelryType.Necklace => "necklace",
            JewelryType.Earring => "pair of earrings",
            JewelryType.Bracelet => "bracelet",
            JewelryType.Set => "jewelry set",
            _ => "jewelry piece",
        };

    /// <summary>Grammatical object pronoun for the noun ("place it/them").</summary>
    public static string Pronoun(JewelryType type) => type is JewelryType.Earring or JewelryType.Set ? "them" : "it";

    /// <summary>Possessive pronoun for the noun ("its/their true size").</summary>
    public static string Possessive(JewelryType type) =>
        type is JewelryType.Earring or JewelryType.Set ? "their" : "its";

    // ─── Identity lock (Google's canonical preservation pattern, stated EARLY — playbook §4.2) ───

    /// <summary>
    /// The identity-preservation sentence — the single most important one in every prompt. Base clause uses
    /// Google's "completely unchanged" pattern; the type-specific tail locks what that type's failure mode
    /// attacks (FormaNova: fidelity/identity ≈ 37% of coded complaints).
    /// </summary>
    public static string IdentityLock(JewelryType type)
    {
        var noun = TypeNoun(type);
        var tail = type switch
        {
            JewelryType.Ring => ", including the prong setting and the band's exact shape and thickness",
            JewelryType.Necklace => ", including the chain's link pattern, the clasp and the pendant's exact shape",
            JewelryType.Earring => ", keeping the two pieces perfectly identical, including their posts and hooks",
            JewelryType.Bracelet => ", including the link pattern, the clasp and the band's width profile",
            JewelryType.Set => ", keeping each piece's own identity fully distinct",
            _ => string.Empty,
        };
        return $"Keep the {noun} completely unchanged — preserve {Possessive(type)} exact metal colour, "
            + $"stone count and layout, proportions, engraving, texture and reflections{tail}. "
            + $"If the requested presentation cannot be achieved without redrawing the {noun}, "
            + $"keep {Possessive(type)} original angle and appearance exactly as captured.";
    }

    // ─── Placement pools (approved card list §B, evidence report §1 — every line is a DIFFERENT photograph,
    //     never an angle variant of its neighbour. Channel/scene weighting note (evidence §7.1): studio/PDP
    //     favours upright-neat, lifestyle favours lying/leaning — both worlds live in the pool; the draw
    //     spreads a 4-set across them. Scene-specific poses (box cushion, coiled-in-dish) live in the owning
    //     tile's PROP cards, not here. ────────────────────────────────────────────────────────────────────

    private static readonly string[] RingPlacements =
    [
        "lying flat on the scene's main surface, tilted just enough for the stone to read clearly",
        "standing upright, turned three-quarters toward the camera",
        "leaning at a relaxed 45-degree angle against a low element of the scene",
        "standing upright against a vertical element of the scene, editorial and architectural",
        "in exact side profile, the band's thickness and curve reading clearly",
        "laid flat facing straight up, the stone and setting seen from directly above",
    ];

    private static readonly string[] NecklacePlacements =
    [
        "laid in a relaxed, natural S-curve with the pendant centred",
        "draped over the edge of a raised element of the scene, the chain flowing down naturally",
        "laid in a full open circle with the pendant centred",
        "hanging so the chain falls naturally and the pendant sits centred",
        "displayed on a simple, elegant display bust",
    ];

    private static readonly string[] EarringPlacements =
    [
        "shown as a perfectly symmetric pair side by side",
        "hanging as a pair with a gentle sense of movement",
        "one standing upright facing the camera, its pair lying flat just in front",
        "both leaning against a low riser of the scene, each fully readable",
    ];

    private static readonly string[] BraceletPlacements =
    [
        "resting in its natural oval curve with the clasp readable",
        "laid open in a gentle line across the surface, end to end",
        "standing on its edge in a gentle circle",
        "draped softly over a low rounded form from the scene",
    ];

    private static readonly string[] SetPlacements =
    [
        "composed in a balanced triangle with breathing room between the pieces",
        "laid out in a clean row with even spacing",
        "the necklace laid in an open circle framing the smaller pieces arranged inside",
        "the necklace draped over a raised element, the companion pieces arranged neatly in front",
    ];

    private static readonly string[] NeutralPlacements =
    [
        "presented naturally on the scene's main surface",
        "raised on a low element of the scene",
        "leaning against a vertical element of the scene",
        "laid flat, seen from directly above",
    ];

    /// <summary>Type-default placement pool (playbook §5.2). Unknown gets safe, type-neutral presentations.</summary>
    public static string[] PlacementsFor(JewelryType type) =>
        type switch
        {
            JewelryType.Ring => RingPlacements,
            JewelryType.Necklace => NecklacePlacements,
            JewelryType.Earring => EarringPlacements,
            JewelryType.Bracelet => BraceletPlacements,
            JewelryType.Set => SetPlacements,
            _ => NeutralPlacements,
        };

    // ─── Light clauses (axis 2 — playbook §5.5; the scene tile never carries light) ─────────────

    /// <summary>
    /// Full light description for one <see cref="LightMode"/>, stored verbatim (reproduce pins the exact
    /// light) and baked into every prompt. Every mode keeps three invariants: true metal colour (13/22),
    /// controlled reflections (16/22, the #1 difficulty), and a pro sparkle accent on gemstones (3/22:
    /// PetaPixel/Orbitvu/Ortery). Only the light's CHARACTER changes per mode — warmth is "see for yourself"
    /// from the cleaned image, so no language-dependent metal detection is needed.
    /// </summary>
    public static string LightClause(LightMode mode) =>
        mode switch
        {
            // The photography-consensus default (18/22 sources: soft/diffused).
            LightMode.SoftStudio =>
                "soft, diffused studio light, matching the light's warmth to the metal you see — warm for gold, "
                    + "cool and clean for white metals and diamonds — always preserving the piece's true metal colour, "
                    + "with controlled, softened reflections and a small directed accent of crisp sparkle on any gemstones",
            // The 2026 editorial trend (Photta/Squareshot/Color Experts): ONE hard source, ONE crisp shadow.
            LightMode.HardShadow =>
                "a single hard directional light casting one crisp, sharply-defined editorial shadow, always "
                    + "preserving the piece's true metal colour, with controlled specular highlights and a small "
                    + "directed accent of crisp sparkle on any gemstones",
            // Evidence-based successor of the old "Golden Hour" preset: warm glow, strictly indoor, never orange.
            LightMode.GoldenHour =>
                "a controlled warm golden-hour studio glow — strictly an indoor studio look, never an outdoor "
                    + "sunset — keeping the metal's true colour without any orange or sepia cast, with controlled, "
                    + "softened reflections and a small directed accent of crisp sparkle on any gemstones",
            _ => throw new ArgumentOutOfRangeException(nameof(mode), mode, "Unknown light mode."),
        };

    // ─── Composition roles (playbook §5.3 — replaces the framing axis; Floating is gone from production) ──

    /// <summary>The role's composition clause — purpose-built optics per role (picupmedia 7-type + GIA/Nikon nuances).</summary>
    public static string RoleComposition(CompositionRole role) =>
        role switch
        {
            CompositionRole.Main =>
                "a clean hero shot at a flattering three-quarter angle, an 85mm look, the piece filling most of the frame",
            CompositionRole.Detail =>
                "an extreme macro close-up on the finest detail — stone facets, engraving or metalwork — a 100mm macro look, the piece edge-to-edge sharp",
            CompositionRole.Styled =>
                "an editorial frame with the scene styled around the piece, generous negative space and no more than three props",
            CompositionRole.TopDown =>
                "a true top-down flat-lay composition with real depth — the piece on a subtly raised, textured "
                    + "surface, controlled shadows keeping the frame dimensional, never a flat lifeless spread",
            _ => throw new ArgumentOutOfRangeException(nameof(role), role, "Unknown composition role."),
        };

    /// <summary>
    /// Channel-aware Auto role order: the destination dictates the most valuable role first, so a low
    /// variation count still yields the right shot(s). Selling surfaces lead with Main (the money shot;
    /// Ecommerce follows with Detail — close-ups sell jewelry); social leads with Styled (stops the scroll)
    /// but keeps Main in the set; Magazine is editorial-first.
    /// </summary>
    public static CompositionRole[] RoleOrderFor(AiStudioChannel channel) =>
        channel switch
        {
            AiStudioChannel.Ecommerce =>
            [
                CompositionRole.Main,
                CompositionRole.Detail,
                CompositionRole.TopDown,
                CompositionRole.Styled,
            ],
            AiStudioChannel.Website =>
            [
                CompositionRole.Main,
                CompositionRole.Styled,
                CompositionRole.Detail,
                CompositionRole.TopDown,
            ],
            AiStudioChannel.InstagramFeed =>
            [
                CompositionRole.Styled,
                CompositionRole.Main,
                CompositionRole.TopDown,
                CompositionRole.Detail,
            ],
            // 9:16 vertical: top-down reads weakest in a tall frame, so it closes the set.
            AiStudioChannel.StoryReels =>
            [
                CompositionRole.Styled,
                CompositionRole.Main,
                CompositionRole.Detail,
                CompositionRole.TopDown,
            ],
            AiStudioChannel.Square =>
            [
                CompositionRole.Styled,
                CompositionRole.Main,
                CompositionRole.TopDown,
                CompositionRole.Detail,
            ],
            AiStudioChannel.Magazine =>
            [
                CompositionRole.Styled,
                CompositionRole.Detail,
                CompositionRole.Main,
                CompositionRole.TopDown,
            ],
            // Unknown channel → the balanced Main-first default.
            _ => [CompositionRole.Main, CompositionRole.Detail, CompositionRole.Styled, CompositionRole.TopDown],
        };

    // ─── Final guard (short END repeat — OpenAI: repeat the preserve list; kept to ONE sentence) ──

    /// <summary>
    /// The closing "do not" sentence — deliberately short since the identity lock already did the heavy
    /// lifting EARLY (Gemini favours positive phrasing); this is just the one-line repeat vendors recommend.
    /// No people/hands, no baked-in text (AI lettering renders garbled). Busts/stands/dishes are placement
    /// options, NOT banned. <paramref name="sceneAvoid"/> is the tile's "avoid" clause; iterate-edit omits it
    /// (no tile to speak for).
    /// </summary>
    public static string EndGuard(JewelryType type, string? sceneAvoid = null)
    {
        var core =
            $"Do not add text, letters, logos, watermarks, people or hands; keep every prop secondary, "
            + $"never covering or cutting across the {TypeNoun(type)}; do not alter or repose the {TypeNoun(type)}";
        return sceneAvoid is null ? $"{core}." : $"{core}; avoid {sceneAvoid}.";
    }

    // ─── Normalization + deterministic sampling machinery ───────────────────────────────────────

    /// <summary>
    /// Normalizes a free-text user direction for prompt injection: collapses every run of whitespace (so a
    /// multi-line direction stays one tidy clause and can't break the prompt's structure) and returns null when
    /// blank. Deliberately does NOT allow/deny-list words — that is an unwinnable cross-language game. The actual,
    /// language-agnostic guarantee is the identity lock + <see cref="EndGuard"/> in every prompt plus the
    /// provider-side <c>safety_tolerance</c>.
    /// </summary>
    public static string? NormalizeDirection(string? userDirection)
    {
        if (string.IsNullOrWhiteSpace(userDirection))
            return null;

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

    /// <summary>
    /// Distinct-draw sampling: for one job seed and dimension salt, consecutive variation indices walk the pool
    /// from a seed-chosen offset with a golden-ratio stride coprime to the pool size — so a 4-image set lands in
    /// four SEPARATE regions of a large pool instead of four neighbouring lines, while still guaranteeing no
    /// repeat until the pool is exhausted (a coprime stride visits every entry exactly once per cycle). A
    /// different job seed starts the walk somewhere else entirely.
    /// </summary>
    public static T PickVaried<T>(IReadOnlyList<T> pool, int seed, int salt, int index)
    {
        var count = pool.Count;
        var offset = (int)((uint)Mix(seed, salt) % (uint)count);
        return pool[(int)(((uint)offset + (uint)index * (uint)CoprimeStride(count)) % (uint)count)];
    }

    /// <summary>Golden-ratio step adjusted to be coprime with the pool size, so the index walk cycles through
    /// the whole pool without repeats. Pools of 1-2 entries degrade to step 1 (nothing to spread).</summary>
    private static int CoprimeStride(int count)
    {
        if (count <= 2)
            return 1;

        var stride = Math.Clamp((int)Math.Round(count * 0.618), 1, count - 1);
        while (Gcd(stride, count) != 1)
            stride = stride == count - 1 ? 1 : stride + 1;
        return stride;
    }

    private static int Gcd(int a, int b)
    {
        while (b != 0)
            (a, b) = (b, a % b);
        return a;
    }

    /// <summary>Deterministic mixer so each dimension draws an independent value from the same job seed.</summary>
    private static int Mix(int seed, int salt) => (int)(((uint)(seed * 31 + salt) * 2654435761) & int.MaxValue);
}
