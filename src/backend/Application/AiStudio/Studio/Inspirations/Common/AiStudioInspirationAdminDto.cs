namespace KuyumSmart.Application.AiStudio.Studio.Inspirations.Common;

/// <summary>
/// One curated gallery item, as the SUPERADMIN curation screen sees it. Reachable only from the SuperAdmin
/// endpoint group, which is what makes it safe for this type — and only this type — to name the source.
///
/// The tenant-facing shape is <see cref="AiStudioInspirationDto"/>, which has no source fields at all.
/// </summary>
public sealed record AiStudioInspirationAdminDto
{
    public int Id { get; init; }

    public string Url { get; init; } = string.Empty;

    /// <summary>The before-image, same field the tenant gallery now carries — the curator judges a render against
    /// what it started from, and reviewing the pair is the whole point of having it here.</summary>
    public string? SourceUrl { get; init; }

    /// <summary>Optional curator-written caption. Null when the image travels without one.</summary>
    public string? Title { get; init; }

    /// <summary>Curator's internal note. Never shown to a tenant.</summary>
    public string? Note { get; init; }

    /// <summary>Localized creative-direction name. A de-listed or renamed direction falls back to its raw key,
    /// so this stays traceable without the screen also carrying the key.</summary>
    public string DirectionName { get; init; } = string.Empty;

    public int UseCount { get; init; }

    public bool IsActive { get; init; }

    /// <summary>Name of the tenant whose render was promoted. Audit trail for the curator — never crosses into
    /// any tenant-reachable response. Null when that tenant has since been soft-deleted.</summary>
    public string? SourceTenantName { get; init; }

    /// <summary>The promoted asset's id, so a curator can find the original in the library. Null when the source
    /// asset has been purged.</summary>
    public int? SourceAssetId { get; init; }
}
