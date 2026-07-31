using KuyumSmart.Domain.AiStudio.Studio;

namespace KuyumSmart.Application.AiStudio.Studio.Channels.Common;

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

    /// <summary>Quality/cost tier implied by this channel (drives the Social/Premium badge).</summary>
    public AiImageTier Tier { get; init; }

    /// <summary>Credits consumed per variation on this channel (social 1.0, premium 1.5).</summary>
    public decimal CreditCost { get; init; }
}
