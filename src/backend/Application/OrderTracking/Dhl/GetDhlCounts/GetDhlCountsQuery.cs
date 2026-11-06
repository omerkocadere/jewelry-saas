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

        // Read from the tabs' index (TenantId, WaitReason, ShippedOn): one pass, a count per reason — the waiting parcels are
        // the reasons that wait, the tied ones none, the set-aside ones their own.
        var parcels = await context
            .DhlParcels.GroupBy(p => p.WaitReason)
            .Select(g => new { Reason = g.Key, Count = g.Count() })
            .ToListAsync(cancellationToken);
        var uploads = await context.DhlUploads.CountAsync(cancellationToken);
        // By the rule of the list the chip opens (HasDoorGap), so the number and the list cannot disagree.
        var doorGaps = await context.DhlParcels.WithAGap(context.TrackedOrders).CountAsync(cancellationToken);

        return new DhlCountsDto(
            parcels.Where(g => g.Reason is not null and not DhlWaitReason.Dismissed).Sum(g => g.Count),
            parcels.Where(g => g.Reason is null).Sum(g => g.Count),
            uploads,
            doorGaps,
            parcels.Where(g => g.Reason is DhlWaitReason.Dismissed).Sum(g => g.Count)
        );
    }
}
