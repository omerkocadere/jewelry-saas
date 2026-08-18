namespace KuyumSmart.Domain.AiStudio.Studio.Inspirations;

/// <summary>
/// Domain errors for the curated inspiration gallery.
/// Pattern: {Entity}.{Feature}.{ErrorType}. DeveloperMessage is English (localized via AppTranslations by Code).
/// </summary>
public static class AiStudioInspirationErrors
{
    /// <summary>The inspiration is gone or de-listed. Covers both "no such row" and "IsActive = false" on the
    /// tenant read path — indistinguishable by design, since a de-listed row is not the tenant's business.</summary>
    public static Error NotFound(int id) =>
        Error.NotFound("AiStudio.Inspiration.NotFound", "Inspiration with ID {0} was not found.", id);

    /// <summary>The curator already promoted this asset. A second row would put the same image in the gallery
    /// twice; the filtered unique index on SourceAssetId is what makes it impossible under a race.</summary>
    public static Error AlreadyPromoted(int assetId) =>
        Error.Conflict(
            "AiStudio.Inspiration.AlreadyPromoted",
            "Asset with ID {0} is already in the inspiration gallery.",
            assetId
        );

    /// <summary>The asset belongs to a tenant other than the configured showcase one. A gallery tile publishes the
    /// SOURCE photograph alongside the render, so only the platform's own images may enter — see
    /// <c>AiStudioInspirationOptions</c>. <c>Conflict</c> rather than <c>Forbidden</c>: the caller (a SuperAdmin)
    /// is fully authorized, it is the chosen ROW that is ineligible.</summary>
    public static Error NotShowcaseTenant(int assetId) =>
        Error.Conflict(
            "AiStudio.Inspiration.NotShowcaseTenant",
            "Asset with ID {0} belongs to another tenant and cannot be published to the gallery.",
            assetId
        );
}
