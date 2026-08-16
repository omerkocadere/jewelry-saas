namespace KuyumSmart.Application.AiStudio.Studio.Inspirations.Common;

/// <summary>
/// One curated gallery item, as a TENANT sees it.
///
/// <para><b>This type deliberately has no field naming the source.</b> No source tenant, no source tenant name,
/// no source asset id, and no source photo URL — the last one especially, since that is the original jeweler's
/// raw product photograph. The isolation rule ("the curator picks, the source is never disclosed") is enforced by
/// this type having nothing to leak, not by a handler remembering to null things out. That is why the curation
/// screen gets its own <see cref="AiStudioInspirationAdminDto"/> instead of this one growing conditional fields:
/// a single DTO with a nulled-for-tenants <c>SourceTenantName</c> is one review slip away from a leak.</para>
///
/// Do not add a source field here. If the curation screen needs one, it belongs on the admin DTO.
/// </summary>
public sealed record AiStudioInspirationDto
{
    public int Id { get; init; }

    /// <summary>Signed CDN URL of the platform's own copy of the image.</summary>
    public string Url { get; init; } = string.Empty;

    /// <summary>Curator-written title.</summary>
    public string Title { get; init; } = string.Empty;

    /// <summary>Localized name of the creative direction (scene) behind this look, so the tile can label it and
    /// the scene filter reads the same vocabulary as the library's.</summary>
    public string DirectionName { get; init; } = string.Empty;

    /// <summary>How many jobs across the whole platform have been rendered from this inspiration. Drives the
    /// default "most used first" ordering and is shown on the tile as social proof.</summary>
    public int UseCount { get; init; }

    /// <summary>Whether the CALLING tenant has starred it. Never another tenant's star.</summary>
    public bool IsFavorite { get; init; }
}
