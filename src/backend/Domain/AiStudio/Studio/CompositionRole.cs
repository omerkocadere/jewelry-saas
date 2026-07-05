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

    /// <summary>A slightly pulled-back frame that reads the piece at a believable real-world size in its scene.</summary>
    Scale = 2,

    /// <summary>Editorial frame — the scene styled around the product, generous negative space, ≤3 props.</summary>
    Styled = 3,
}
