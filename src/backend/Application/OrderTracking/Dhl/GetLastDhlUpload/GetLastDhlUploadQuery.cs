using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Application.OrderTracking.Dhl.GetLastDhlUpload;

/// <summary>
/// The tenant's latest upload of DHL's export, summed up as the page shows it above the list; null before the first.
/// </summary>
/// <remarks>
/// Read again later, the summary names the rows it could not read by tracking number alone: their sheet row and the
/// reason are known only in the answer to the upload itself.
/// </remarks>
public sealed record GetLastDhlUploadQuery : IQuery<DhlUploadDto?>, ITenantScoped;

internal sealed class GetLastDhlUploadQueryHandler(IApplicationDbContext context)
    : IQueryHandler<GetLastDhlUploadQuery, DhlUploadDto?>
{
    public async Task<Result<DhlUploadDto?>> Handle(GetLastDhlUploadQuery request, CancellationToken cancellationToken)
    {
        if (!await DhlSwitch.IsOnAsync(context, cancellationToken))
            return Result.Failure<DhlUploadDto?>(OrderTrackingErrors.DhlOff);

        var upload = await context
            .DhlUploads.AsNoTracking()
            .OrderByDescending(u => u.Created)
            .ThenByDescending(u => u.Id)
            .FirstOrDefaultAsync(cancellationToken);
        if (upload is null)
            return Result.Success<DhlUploadDto?>(null);

        return await DhlUploadDtos.ToDtoAsync(
            context,
            upload,
            [.. upload.UnreadTrackingNumbers.Select(number => new DhlUnreadRowDto(null, number, null))],
            cancellationToken
        );
    }
}
