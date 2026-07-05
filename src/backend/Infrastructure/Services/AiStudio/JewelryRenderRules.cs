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
            + $"stone count and layout, proportions, engraving, texture and reflections{tail}.";
    }

    // ─── Placement pools (type-default presentation; evidence: ring angled 6/22 · necklace drape 5/22,
    //     bust only 2/22 = an OPTION in the pool, never the default · earrings hanging 4/22 / flat pair 2/22 ·
    //     bracelet via targeted sweep 2026-07: coiled/semi-circular (Tom Crowl) + flat-lay from directly above
    //     (Pixel Retouching); "clasp readable" is our inference, no source states it · set: pieces separated with
    //     breathing room (JCK ≤3 pieces + Tom Crowl visual-flow) — playbook §5.2 has the per-claim tags).
    //     These are CONCRETE scene decisions the viewer can see — the axis the old adjective pools never had. ──

    private static readonly string[] RingPlacements =
    [
        "standing upright at a gentle angle so the stone and the band both read clearly",
        "standing upright, tilted three-quarters toward the camera",
        "resting at a relaxed 45-degree lean against a low element of the scene",
        "upright and centred, facing the camera straight on",
    ];

    private static readonly string[] NecklacePlacements =
    [
        "draped naturally over a low element of the scene in a soft curve",
        "laid in a relaxed, natural S-curve with the pendant centred",
        "hanging so the chain falls naturally and the pendant sits centred",
        "displayed on a simple, elegant display bust",
    ];

    private static readonly string[] EarringPlacements =
    [
        "shown as a perfectly symmetric pair hanging side by side",
        "laid flat as a mirrored pair with even spacing",
        "one hanging from a minimal stand, its pair resting just beside it",
        "propped upright side by side, angled slightly toward each other",
    ];

    private static readonly string[] BraceletPlacements =
    [
        "resting in its natural oval curve with the clasp readable",
        "standing on its edge in a gentle circle",
        "draped softly over a low rounded form from the scene",
        "laid flat in an open curve, photographed from directly above",
    ];

    private static readonly string[] SetPlacements =
    [
        "arranged as an orderly group, every piece clearly separated",
        "composed in a balanced triangle with breathing room between the pieces",
        "laid out in a clean row with even spacing",
        "grouped around the hero piece, the companions set slightly back",
    ];

    private static readonly string[] NeutralPlacements =
    [
        "presented naturally on the scene's surface",
        "placed at a gentle angle that flatters its form",
        "resting with its most detailed side toward the camera",
        "positioned slightly off-centre with generous negative space",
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
            CompositionRole.Scale =>
                "a slightly pulled-back frame that shows the piece at a believable real-world size within the scene",
            CompositionRole.Styled =>
                "an editorial frame with the scene styled around the piece, generous negative space and no more than three props",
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
                CompositionRole.Scale,
                CompositionRole.Styled,
            ],
            AiStudioChannel.Website =>
            [
                CompositionRole.Main,
                CompositionRole.Styled,
                CompositionRole.Detail,
                CompositionRole.Scale,
            ],
            AiStudioChannel.InstagramFeed =>
            [
                CompositionRole.Styled,
                CompositionRole.Main,
                CompositionRole.Detail,
                CompositionRole.Scale,
            ],
            AiStudioChannel.StoryReels =>
            [
                CompositionRole.Styled,
                CompositionRole.Main,
                CompositionRole.Scale,
                CompositionRole.Detail,
            ],
            AiStudioChannel.Square =>
            [
                CompositionRole.Styled,
                CompositionRole.Main,
                CompositionRole.Detail,
                CompositionRole.Scale,
            ],
            AiStudioChannel.Magazine =>
            [
                CompositionRole.Styled,
                CompositionRole.Detail,
                CompositionRole.Main,
                CompositionRole.Scale,
            ],
            // Unknown channel → the balanced Main-first default.
            _ => [CompositionRole.Main, CompositionRole.Detail, CompositionRole.Styled, CompositionRole.Scale],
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
        var core = $"Do not add text, letters, logos, watermarks, people or hands; do not alter the {TypeNoun(type)}";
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
    /// from a seed-chosen offset — so within one Explore set every variation draws a DIFFERENT entry (as long as
    /// the pool holds ≥ the variation count; smaller pools wrap, which merely repeats a draw), while a different
    /// job seed starts the walk somewhere else entirely.
    /// </summary>
    public static string PickVaried(IReadOnlyList<string> pool, int seed, int salt, int index) =>
        pool[(int)((uint)(Mix(seed, salt) + index) % (uint)pool.Count)];

    /// <summary>Deterministic mixer so each dimension draws an independent value from the same job seed.</summary>
    private static int Mix(int seed, int salt) => (int)(((uint)(seed * 31 + salt) * 2654435761) & int.MaxValue);
}
