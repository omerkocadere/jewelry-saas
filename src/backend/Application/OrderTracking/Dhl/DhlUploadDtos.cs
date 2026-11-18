using KuyumSmart.Application.Common.UserNames;
using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Application.OrderTracking.Dhl;

/// <summary>An upload as the Kargolar page reads it: the summary the upload itself answered with, or the one read again later.</summary>
internal static class DhlUploadDtos
{
    /// <summary>
    /// The upload's summary and the name of the person who uploaded it (null when the account is gone).
    /// <paramref name="unread"/> is what the answer to the upload itself knows of the rows it could not read — their sheet
    /// row and why; read again later, only the tracking numbers were kept.
    /// </summary>
    public static async Task<DhlUploadDto> ToDtoAsync(
        IApplicationDbContext context,
        DhlUpload upload,
        IReadOnlyList<DhlUnreadRowDto> unread,
        CancellationToken cancellationToken
    )
    {
        var names = await context.Users.ResolveAsync([upload.CreatedBy], cancellationToken);
        return ToDto(upload, names.Find(upload.CreatedBy)?.DisplayName, unread);
    }

    /// <summary>
    /// Uploads read again later — the journal's page — their uploaders' names read in one go. Each names the rows it could
    /// not read by tracking number alone.
    /// </summary>
    public static async Task<IReadOnlyList<DhlUploadDto>> ToDtosAsync(
        IApplicationDbContext context,
        IReadOnlyList<DhlUpload> uploads,
        CancellationToken cancellationToken
    )
    {
        var names = await context.Users.ResolveAsync([.. uploads.Select(u => u.CreatedBy)], cancellationToken);
        return [.. uploads.Select(u => ToDto(u, names.Find(u.CreatedBy)?.DisplayName, ReadAgain(u)))];
    }

    /// <summary>The rows an upload could not read, as kept: their tracking numbers, without the row or the reason.</summary>
    public static IReadOnlyList<DhlUnreadRowDto> ReadAgain(DhlUpload upload) =>
        [.. upload.UnreadTrackingNumbers.Select(number => new DhlUnreadRowDto(null, number, null))];

    private static DhlUploadDto ToDto(DhlUpload upload, string? uploadedBy, IReadOnlyList<DhlUnreadRowDto> unread) =>
        new(
            upload.Id,
            upload.Created,
            uploadedBy,
            upload.FileName,
            upload.Rows,
            upload.Tied,
            upload.Updated,
            upload.Waiting,
            upload.Dismissed,
            upload.Skipped,
            upload.Unreadable,
            unread,
            upload.LastRefusedShipDay,
            upload.RangeFrom,
            upload.RangeTo
        );
}
