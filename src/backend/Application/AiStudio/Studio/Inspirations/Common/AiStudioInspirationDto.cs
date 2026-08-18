namespace KuyumSmart.Application.AiStudio.Studio.Inspirations.Common;

/// <summary>
/// One curated gallery item, as a TENANT sees it.
///
/// <para><b>This type names no source IDENTITY.</b> No source tenant, no source tenant name, no source asset id.
/// That rule is enforced by the type having nothing to leak, not by a handler remembering to null things out —
/// which is why the curation screen gets its own <see cref="AiStudioInspirationAdminDto"/> rather than this one
/// growing conditional fields: a single DTO with a nulled-for-tenants <c>SourceTenantName</c> is one review slip
/// away from a leak. Do not add an identity field here.</para>
///
/// <para><b><see cref="SourceUrl"/> is the one deliberate exception, and it is paid for upstream</b> (user
/// decision, 2026-08-17). This type used to forbid a source photo URL outright, on the grounds that it is another
/// jeweler's raw product shot. The ban is gone because the premise is: promotion now REQUIRES the asset to belong
/// to the configured showcase tenant (<c>AiStudioInspirationOptions.ShowcaseTenantId</c>), so every photograph
/// this field can carry is the platform's own. The safety lives in the promote handler, not here.</para>
///
/// <para>Which means the two are one mechanism: widening that option republishes strangers' photographs through
/// this field, silently and platform-wide. Neither may be changed without the other.</para>
/// </summary>
public sealed record AiStudioInspirationDto
{
    public int Id { get; init; }

    /// <summary>Signed CDN URL of the platform's own copy of the image.</summary>
    public string Url { get; init; } = string.Empty;

    /// <summary>Signed CDN URL of the product photograph this look was rendered from, so the tile can show the
    /// before/after the way the library's own tile does. Null for rows curated before the gallery kept one, and for
    /// any row whose source job carried no source key — the tile simply drops the thumbnail.</summary>
    public string? SourceUrl { get; init; }

    /// <summary>Optional curator-written caption. Null when the image travels without one.</summary>
    public string? Title { get; init; }

    /// <summary>Localized name of the creative direction (scene) behind this look, so the tile can label it and
    /// the scene filter reads the same vocabulary as the library's.</summary>
    public string DirectionName { get; init; } = string.Empty;

    /// <summary>How many jobs across the whole platform have been rendered from this inspiration. Drives the
    /// default "most used first" ordering and is shown on the tile as social proof.</summary>
    public int UseCount { get; init; }

    /// <summary>Whether the CALLING tenant has starred it. Never another tenant's star.</summary>
    public bool IsFavorite { get; init; }
}
