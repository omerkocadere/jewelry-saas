namespace KuyumSmart.Domain.AiStudio.Studio;

/// <summary>
/// What the jeweler expects from a multi-variation set (playbook §5.6 — Pebblely's proven "similar vs varied"
/// split). <see cref="Explore"/> (default) draws a DIFFERENT concrete scene combination per variation (palette,
/// props, placement — distinct draws from the scene family's pools) so a 4-up is four genuinely different frames.
/// <see cref="Consistent"/> draws the combination ONCE and holds it across the set — only the composition role
/// (angle/crop) varies — for catalog series that must match. Recipe-reuse ("generate in this style") implies
/// consistent scene dimensions regardless of this flag.
/// </summary>
public enum VariationMode
{
    /// <summary>Vary the concrete scene per variation (default) — social/discovery sets.</summary>
    Explore = 0,

    /// <summary>Hold one drawn scene across the set; only the role varies — catalog series.</summary>
    Consistent = 1,
}
