namespace KuyumSmart.Domain.AiStudio.Studio.Directions;

/// <summary>How much of the frame the piece should occupy in this direction's world — the second physical fact
/// (alongside <see cref="SurfaceMode"/>) the composer cannot read reliably out of the free-text
/// <see cref="CreativeDirection.DirectionSentence"/>. Before it existed every direction got the same framing
/// order, so a marketplace packshot and an editorial spread were told to compose identically; and that order
/// asked only for a MARGIN, never for a size, which a piece filling 70% of the frame satisfies. Code-owned per
/// direction so it holds on the deterministic fallback path too. Persisted as int — never reorder.</summary>
public enum SubjectScale
{
    /// <summary>The clear subject at roughly a third of the frame's long edge, the scene and open space carrying
    /// the rest. The default. Measured premium campaign work sits in the 25–40% band (the BOSS bracelet campaign
    /// lands near 30%) — far below the ~70% an unguided edit inherits from a close-shot source photo.</summary>
    Balanced = 0,

    /// <summary>Fills the frame the way a marketplace listing demands, ~85% of the long edge. Amazon requires at
    /// least 85% for a main image and Google Merchant asks for 75–90%, so on a packshot "big" is the correct
    /// answer rather than the bug it looks like elsewhere.</summary>
    Fill = 1,

    /// <summary>Small inside generous negative space — the editorial spread, where the composition is mostly
    /// air and the piece is a punctuation mark rather than the whole sentence.</summary>
    Airy = 2,
}
