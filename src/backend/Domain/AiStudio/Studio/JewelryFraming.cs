namespace KuyumSmart.Domain.AiStudio.Studio;

/// <summary>
/// One concrete jewelry camera framing — the angle a single rendered variation is shot at. These are exactly the
/// four framings the jeweler can pin via <see cref="AiStudioShotType"/>: this enum is that same set <b>minus
/// <c>Auto</c></b>, because <c>Auto</c> means "spread the framings across the set", not a framing a single image
/// can have. Modelling it as its own four-value type makes the illegal state — a variation that is "Auto" —
/// unrepresentable, so the prompt builders can never silently fall back to a generic shot. The per-framing prompt
/// text and the per-channel Auto priority live in the composer's render rules (JewelryRenderRules:
/// FramingOpener / CompositionFor / FramingOrderFor). The chosen framing is baked into the variation's prompt and
/// recorded as audit metadata on the asset (<c>AiStudioAsset.Framing</c>); it is NOT stored in the reproduce
/// recipe, because reproduction re-varies framing per the new job rather than pinning it.
/// </summary>
// Member order mirrors AiStudioShotType (Hero, FlatLay, Macro, Floating) so the 1:1 mapping in
// TemplateSceneComposer.ResolveFraming is a plain same-name match with no translation table.
public enum JewelryFraming
{
    /// <summary>Clean, faithful three-quarter hero shot — the safe, catalog-grade variation.</summary>
    Hero = 0,

    /// <summary>Styled overhead top-down flat-lay on the preset's surface.</summary>
    FlatLay = 1,

    /// <summary>Tight macro emphasizing stone facets / metal texture / engraving.</summary>
    Macro = 2,

    /// <summary>Bolder editorial take — the product floating with dramatic lighting and a soft drop shadow.</summary>
    Floating = 3,
}
