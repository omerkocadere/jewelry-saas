namespace KuyumSmart.Domain.AiStudio.Studio.Directions;

/// <summary>Whether this direction's world puts a tangible surface under the piece — the one physical fact the
/// composer cannot infer from the free-text <see cref="CreativeDirection.DirectionSentence"/>, and the one it must
/// get right: ordering a contact shadow into a seamless white packshot (or omitting it from a marble slab) is the
/// exact contradiction class Motor v2 exists to kill. Code-owned per direction rather than left to the planner's
/// prose, so it holds on the deterministic fallback path too. Persisted as int — never reorder.</summary>
public enum SurfaceMode
{
    /// <summary>The piece rests on a real surface: contact shadow where they meet, and the reflections that
    /// surface would naturally produce. The default, and right for every scene-bearing direction.</summary>
    Grounded = 0,

    /// <summary>No surface at all — a clean cutout on a seamless background. No pedestal, no contact shadow, no
    /// environmental reflections (a seamless sweep produces none). The e-commerce packshot.</summary>
    Seamless = 1,

    /// <summary>The concept decides: resting or deliberately suspended, whichever the idea calls for. Reserved for
    /// directions whose whole point is an unexpected take — never a way to dodge the choice.</summary>
    ConceptLed = 2,
}
