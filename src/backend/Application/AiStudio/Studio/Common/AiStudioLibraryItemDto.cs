using KuyumSmart.Domain.AiStudio.Studio;

namespace KuyumSmart.Application.AiStudio.Studio.Common;

/// <summary>One stored variation in the tenant's render library (gallery item).</summary>
public sealed record AiStudioLibraryItemDto
{
    public int Id { get; init; }
    public int JobId { get; init; }
    public int VariationNumber { get; init; }

    /// <summary>The composition role this variation was rendered as (Main / Detail / Scale / Styled); <c>null</c>
    /// for legacy rows produced before roles were captured. Lets the gallery badge each image with its purpose.</summary>
    public CompositionRole? Role { get; init; }

    /// <summary>Whether the jeweler has starred this variation. Drives the gallery star and the favorites-only filter.</summary>
    public bool IsFavorite { get; init; }

    /// <summary>True when this item IS a Print/4K master (its job was an upscale). Drives the gallery's "4K"
    /// badge and hides the upscale action — upscaling an upscale would charge a credit for zero gain.</summary>
    public bool IsUpscale { get; init; }

    /// <summary>Signed CDN URL for the asset image.</summary>
    public string Url { get; init; } = string.Empty;
}
