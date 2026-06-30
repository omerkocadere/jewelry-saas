using KuyumSmart.Domain.AiStudio.Studio;

namespace KuyumSmart.Application.AiStudio.Studio.Common;

/// <summary>One stored variation in the tenant's render library (gallery item).</summary>
public sealed record AiStudioLibraryItemDto
{
    public int Id { get; init; }
    public int JobId { get; init; }
    public int VariationNumber { get; init; }

    /// <summary>The camera framing this variation was rendered at (Hero / FlatLay / Macro / Floating); <c>null</c>
    /// for legacy rows produced before framing was captured. Lets the gallery badge each image with its shot type.</summary>
    public JewelryFraming? Framing { get; init; }

    /// <summary>Whether the jeweler has starred this variation. Drives the gallery star and the favorites-only filter.</summary>
    public bool IsFavorite { get; init; }

    /// <summary>Signed CDN URL — temporarily holds AssetKey after paging; replaced in-memory via `with` since URL signing is not SQL-translatable.</summary>
    public string Url { get; init; } = string.Empty;
}
