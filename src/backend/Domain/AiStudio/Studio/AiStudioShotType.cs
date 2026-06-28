namespace KuyumSmart.Domain.AiStudio.Studio;

/// <summary>
/// Optional camera framing the jeweler can steer in the advanced flow. <see cref="Auto"/> (default) lets the
/// variety engine vary the shot type across variations; an explicit value pins every variation to one framing.
/// Grounded in jewelry photography practice (hero 3/4, top-down flat-lay, macro detail, floating product).
/// </summary>
public enum AiStudioShotType
{
    /// <summary>Engine varies framing across variations (default).</summary>
    Auto = 0,

    /// <summary>3/4 angle hero shot (shows a ring's band, a pendant's drape).</summary>
    Hero = 1,

    /// <summary>Top-down overhead flat-lay.</summary>
    FlatLay = 2,

    /// <summary>Tight macro close-up emphasizing engraving / stone detail.</summary>
    Macro = 3,

    /// <summary>Suspended/floating product with dramatic shadow.</summary>
    Floating = 4,
}
