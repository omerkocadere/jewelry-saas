using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Application.OrderTracking.Dhl.GetDhlUploads;

/// <summary>
/// The upload journal: every upload of DHL's export the tenant made, newest first, a page at a time — when, by whom, the
/// days the report covered and what became of its rows.
/// </summary>
/// <remarks>
/// <para>Read again later, an upload names the rows it could not read by tracking number alone: their sheet row and the
/// reason are known only in the answer to the upload itself. An upload made before the journal kept the report's days
/// names none.</para>
/// <para>A tenant with the DHL switch off has no page (<see cref="OrderTrackingErrors.DhlOff"/>).</para>
/// </remarks>
public sealed record GetDhlUploadsQuery : QueryParamsBase, IQuery<PaginatedList<DhlUploadDto>>, ITenantScoped;

internal sealed class GetDhlUploadsQueryHandler(IApplicationDbContext context)
    : IQueryHandler<GetDhlUploadsQuery, PaginatedList<DhlUploadDto>>
{
    public async Task<Result<PaginatedList<DhlUploadDto>>> Handle(
        GetDhlUploadsQuery request,
        CancellationToken cancellationToken
    )
    {
        if (!await DhlSwitch.IsOnAsync(context, cancellationToken))
            return Result.Failure<PaginatedList<DhlUploadDto>>(OrderTrackingErrors.DhlOff);

        var page = await context
            .DhlUploads.AsNoTracking()
            .OrderByDescending(u => u.Created)
            .ThenByDescending(u => u.Id)
            .PageByAsync(request, cancellationToken);
        var uploads = await DhlUploadDtos.ToDtosAsync(context, [.. page.Items], cancellationToken);

        return new PaginatedList<DhlUploadDto>(uploads, page.TotalCount, page.PageNumber, page.PageSize);
    }
}
