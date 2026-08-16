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
}
