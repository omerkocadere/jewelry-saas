using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Application.OrderTracking.Dhl.GetDhlCounts;

/// <summary>
/// Where the tenant's parcels stand — how many wait for a person and how many are tied, from every upload, not only the
/// last file — and how many uploads the journal holds: the Kargolar page's chips and tab counts, whatever its filter shows.
/// </summary>
/// <remarks>
/// <para>A read of its own, not fields of the last upload's summary: a tie or an untie moves these counts and no upload
/// is made, and the page reads them again after either without reading the upload again.</para>
/// <para>A tenant with the DHL switch off has no page (<see cref="OrderTrackingErrors.DhlOff"/>).</para>
/// </remarks>
public sealed record GetDhlCountsQuery : IQuery<DhlCountsDto>, ITenantScoped;

internal sealed class GetDhlCountsQueryHandler(IApplicationDbContext context)
    : IQueryHandler<GetDhlCountsQuery, DhlCountsDto>
{
    public async Task<Result<DhlCountsDto>> Handle(GetDhlCountsQuery request, CancellationToken cancellationToken)
    {
        if (!await DhlSwitch.IsOnAsync(context, cancellationToken))
            return Result.Failure<DhlCountsDto>(OrderTrackingErrors.DhlOff);

        // Read from the waiting list's index (TenantId, WaitReason, ShippedOn): one pass, both counts.
        var parcels = await context
            .DhlParcels.GroupBy(p => p.WaitReason != null)
            .Select(g => new { Waiting = g.Key, Count = g.Count() })
            .ToListAsync(cancellationToken);
        var uploads = await context.DhlUploads.CountAsync(cancellationToken);

        return new DhlCountsDto(
            parcels.Where(g => g.Waiting).Sum(g => g.Count),
            parcels.Where(g => !g.Waiting).Sum(g => g.Count),
            uploads
        );
    }
}
