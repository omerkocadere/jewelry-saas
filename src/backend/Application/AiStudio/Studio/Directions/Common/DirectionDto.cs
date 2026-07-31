namespace KuyumSmart.Application.AiStudio.Studio.Directions.Common;

/// <summary>
/// Catalog view of a creative direction for the picker grid — descriptive metadata only. The direction
/// sentence and avoid clause (the actual prompt content the composer folds into every render) stay
/// internal; they are never surfaced to the client.
/// </summary>
/// <param name="ThumbnailUrl">CloudFront-signed URL of the direction's picker thumbnail (resolved in-memory by
/// the asset service, valid until the next UTC midnight — see <c>GetCreativeDirectionsQuery</c>), or null when
/// no thumbnail is set.</param>
public sealed record DirectionDto(
    string Key,
    string DisplayName,
    string Description,
    int SortOrder,
    bool IsActive,
    string? ThumbnailUrl
);
