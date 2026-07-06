namespace KuyumSmart.Domain.AiStudio.Studio;

/// <summary>
/// The light-mood axis of a render — a modifier ON TOP of the scene tile, never part of it (playbook §5.5,
/// axis 2: "zemin ≠ ışık-ruhu"). Catalog v2: the user is never asked for light. A <c>SceneFamily</c> declares
/// which modes suit it (<c>SceneFamily.CompatibleLightModes</c>, in recommendation order) and the composer
/// draws one per variation like any other card, turning it into the prompt's full light clause
/// (<c>JewelryRenderRules.LightClause</c>).
/// </summary>
public enum LightMode
{
    /// <summary>Soft, diffused studio light — the photography-consensus default (18/22 sources).</summary>
    SoftStudio = 0,

    /// <summary>One hard directional light casting a single crisp shadow — the 2026 editorial trend
    /// (Photta / Squareshot / Color Experts).</summary>
    HardShadow = 1,

    /// <summary>Controlled warm golden glow — strictly an indoor studio look, never an outdoor sunset
    /// (Photta / GemFind; the evidence-based successor of the old "Golden Hour" preset).</summary>
    GoldenHour = 2,
}
