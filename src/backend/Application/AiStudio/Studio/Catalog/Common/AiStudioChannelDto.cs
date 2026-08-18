using KuyumSmart.Domain.AiStudio.Studio;

namespace KuyumSmart.Application.AiStudio.Studio.Catalog.Common;

/// <summary>
/// Catalog view of a publishing channel for the create-flow picker. Mirrors the immutable
/// <see cref="AiStudioChannelDefinition"/> so the frontend can show the aspect ratio, quality tier badge, and
/// the exact per-variation credit cost it will be charged — read from the same single source of truth the
/// backend charges against (no client-side drift).
/// </summary>
public sealed record AiStudioChannelDto
{
    public AiStudioChannel Channel { get; init; }

    /// <summary>Master output width in pixels (the frontend derives the aspect ratio from width:height).</summary>
    public int Width { get; init; }

    /// <summary>Master output height in pixels.</summary>
    public int Height { get; init; }

    /// <summary>Quality tier. Every channel is <see cref="AiImageTier.Premium"/> (a 2K master) now that the tier
    /// split is gone; kept because it is persisted on historical assets.</summary>
    public AiImageTier Tier { get; init; }

    /// <summary>Credits consumed per variation. Flat 1.0 across every channel.</summary>
    public decimal CreditCost { get; init; }
}
