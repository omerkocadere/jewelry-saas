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
        return new DhlUploadDto(
            upload.Id,
            upload.Created,
            names.Find(upload.CreatedBy)?.DisplayName,
            upload.FileName,
            upload.Rows,
            upload.Tied,
            upload.Updated,
            upload.Waiting,
            upload.Skipped,
            upload.Unreadable,
            unread,
            upload.LastRefusedShipDay
        );
    }
}
