namespace KuyumSmart.Domain.AiStudio.Studio;

/// <summary>How far a variation may drift from the source view. Code-owned (never the planner's decision): the
/// source angle is an anchor, not a prison — a subtle, plausible perspective nudge adds variety, but large
/// re-angles / hidden-surface generation stay behind the explicit "Different angle" action (single-image new
/// angles are under-constrained — Zero-1-to-3). Persisted per <c>AiStudioAsset</c> as int — never reorder.</summary>
public enum AngleFreedom
{
    /// <summary>Hold the source view; only tiny settling as scene placement requires.</summary>
    SourceClose = 0,

    /// <summary>A subtle, plausible orientation/perspective adjustment, same principal visible surfaces.</summary>
    Subtle = 1,
}

/// <summary>Assigns each variation slot its angle budget: strict alternation starting on the anchor, so index 0 —
/// and every single-variation job — is always the faithful <see cref="AngleFreedom.SourceClose"/>, and a re-angle
/// never takes the lead slot nor more than half the set (4 variations → 2 re-angled, 3 → 1).
/// Rationale (2026-07-30): a subtle re-angle forces the edit model to
/// reconstruct the piece, degrading fidelity on subtle/plain pieces (a plain band, a fine engraving) even though
/// bold, patterned pieces survive it. Anchor-first keeps the lead render safe and confines the re-angle risk to a
/// non-leading slot, so on partial-success delivery a weak alternate never sinks the set.</summary>
public static class AngleBudget
{
    public static AngleFreedom For(int index) => index % 2 == 0 ? AngleFreedom.SourceClose : AngleFreedom.Subtle;
}
