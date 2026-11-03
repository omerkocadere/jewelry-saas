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
/// <para>Paging alone: the journal has one order and nothing to search, so it takes neither sort nor term (no
/// <see cref="QueryParamsBase"/>).</para>
/// </remarks>
public sealed record GetDhlUploadsQuery : IQuery<PaginatedList<DhlUploadDto>>, ITenantScoped
{
    /// <summary>The page, from 1; the first when not given.</summary>
    public int? PageNumber { get; init; }

    /// <summary>Uploads a page, at most <see cref="QueryParamsBase.MaxPageSize"/>; 25 when not given.</summary>
    public int? PageSize { get; init; }
}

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

        var page = await PaginatedList<DhlUpload>.CreateAsync(
            context.DhlUploads.AsNoTracking().OrderByDescending(u => u.Created).ThenByDescending(u => u.Id),
            Math.Max(request.PageNumber ?? 1, 1),
            Math.Clamp(request.PageSize ?? 25, 1, QueryParamsBase.MaxPageSize),
            cancellationToken
        );
        var uploads = await DhlUploadDtos.ToDtosAsync(context, [.. page.Items], cancellationToken);

        return new PaginatedList<DhlUploadDto>(uploads, page.TotalCount, page.PageNumber, page.PageSize);
    }
}
