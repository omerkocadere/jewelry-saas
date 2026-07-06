namespace KuyumSmart.Domain.AiStudio.Studio;

/// <summary>
/// The job a single variation does in the set — WHAT the image is for, not a camera angle to cycle. Replaces the
/// old <c>JewelryFraming</c>/<c>AiStudioShotType</c> axis (playbook §5.3): framings varied the camera for its own
/// sake (and produced context-free "floating jewelry"); roles compose each image around a purpose. The channel
/// decides the Auto role order (selling surfaces lead with <see cref="Main"/>, social leads with
/// <see cref="Styled"/>); the jeweler can pin one role for the whole set. Deliberate levitation returns only as a
/// user-chosen scene tile in the catalog phase — no role ever floats the product.
/// </summary>
public enum CompositionRole
{
    /// <summary>The clean hero selling shot — type-default presentation, product dominant (85mm look).</summary>
    Main = 0,

    /// <summary>Macro close-up on stones/engraving/metalwork (100mm macro look, edge-to-edge sharp product).</summary>
    Detail = 1,

    // 2 was Scale ("pulled-back real-world size") — retired 2026-07 (catalog v2): it duplicated Main, and the
    // size guarantee already rides in every prompt as a sentence. The value is never reused so persisted ints
    // can't shift meaning; the SceneCatalogV2 migration remapped stored 2s to Main.

    /// <summary>Editorial frame — the scene styled around the product, generous negative space, ≤3 props.</summary>
    Styled = 3,

    /// <summary>True top-down flat-lay (evidence report §2: a distinct composition TYPE — dedicated guides,
    /// 5/16 real frames). Always dimensional — raised textured surface + controlled shadows — never a lifeless
    /// flat spread (Hogan: flat-dead composition cheapens luxury).</summary>
    TopDown = 4,
}
