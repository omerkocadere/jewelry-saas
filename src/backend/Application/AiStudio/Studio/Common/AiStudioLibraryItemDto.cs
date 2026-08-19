namespace KuyumSmart.Application.AiStudio.Studio.Common;

/// <summary>One stored variation in the tenant's render library (gallery item).</summary>
public sealed record AiStudioLibraryItemDto
{
    public int Id { get; init; }
    public int JobId { get; init; }
    public int VariationNumber { get; init; }

    /// <summary>Whether the jeweler has starred this variation. Drives the gallery star and the favorites-only filter.</summary>
    public bool IsFavorite { get; init; }

    /// <summary>True when this item IS a Print/4K master (its job was an upscale). Drives the gallery's "4K"
    /// badge and hides the upscale action — upscaling an upscale would charge a credit for zero gain.</summary>
    public bool IsUpscale { get; init; }

    /// <summary>Signed CDN URL for the asset image.</summary>
    public string Url { get; init; } = string.Empty;

    /// <summary>Localized name of the creative direction (scene) this variation was rendered for, so the library
    /// card shows which scene produced it — not just "Variation N". Empty when the source job carried no direction.</summary>
    public string DirectionName { get; init; } = string.Empty;

    /// <summary>Signed CDN URL of the original source photo this variation was rendered from, so the jeweler can
    /// open what it started from. Null only if the owning job carries no source key — defensive: every job that
    /// ever produced an asset has one, edit/upscale included (those point straight at the source asset's key).</summary>
    public string? SourceUrl { get; init; }

    /// <summary>Owning tenant's display name, so a SuperAdmin browsing the whole platform can tell whose image a
    /// tile is. <b>Populated for SuperAdmin only</b> — nulled on the way out for every tenant-role caller, who by
    /// construction only ever sees their own rows and would learn nothing from it. Also null when the tenant has
    /// been soft-deleted, in which case the card simply hides the badge.</summary>
    public string? TenantName { get; init; }

    /// <summary>Id of this asset's row in <c>AiStudioInspirations</c>, or null if it has never been promoted.
    /// Drives the library tile's promote/remove toggle so a curator sees accurate state across page loads and
    /// sessions instead of only what they promoted just now. <b>Populated for SuperAdmin only</b> — the same rule
    /// as <see cref="TenantName"/>, since promoting is a SuperAdmin-only action to begin with.</summary>
    public int? InspirationId { get; init; }
}
