using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Application.OrderTracking.Dhl;

/// <summary>
/// Whether the orders a DHL parcel is tied to expect the amount at the door that DHL collected (<see cref="DhlDoorGapDto"/>),
/// asked of one parcel in memory and of every parcel in the database.
/// </summary>
/// <remarks>
/// A gap needs both sides to speak: an order that does not say how it is paid (<see cref="TrackedOrder.ExpectedDoorAmount"/>
/// null) has no door to compare, so a parcel holding one has none. The several orders of one box are weighed together
/// against the one figure DHL has for the box. The two forms read the same rule; <c>DhlParcelListTests</c> holds them to it.
/// </remarks>
internal static class DhlDoorGaps
{
    /// <summary>
    /// The gap between what DHL collected and what the orders expect, summed; null when nothing is tied, when any order says
    /// nothing of its door, and when the two agree.
    /// </summary>
    public static DhlDoorGapDto? Of(decimal dhl, IEnumerable<decimal?> expected)
    {
        var amounts = expected.ToList();
        if (amounts.Count == 0 || amounts.Contains(null))
            return null;

        var orders = amounts.Sum(amount => amount!.Value);
        return orders == dhl ? null : new DhlDoorGapDto(dhl, orders);
    }

    /// <summary>The gap of one tied parcel, read for the order's drawer; null when the parcel is gone or has none.</summary>
    public static async Task<DhlDoorGapDto?> OfParcelAsync(
        IApplicationDbContext context,
        int parcelId,
        CancellationToken cancellationToken
    )
    {
        var dhl = await context
            .DhlParcels.AsNoTracking()
            .Where(p => p.Id == parcelId)
            .Select(p => (decimal?)p.DoorAmount)
            .FirstOrDefaultAsync(cancellationToken);
        if (dhl is null)
            return null;

        var holders = await DhlParcelFilter.HoldersAsync(
            context.TrackedOrders.Where(o => o.DhlParcelId == parcelId),
            cancellationToken
        );
        return Of(dhl.Value, holders[parcelId].Select(o => o.ExpectedDoorAmount));
    }

    /// <summary>
    /// The parcels with a gap, as the database reads it: tied to orders, every one of them saying how it is paid, and their
    /// expected amounts adding up to something other than the parcel's <see cref="DhlParcel.DoorAmount"/>.
    /// </summary>
    /// <param name="orders">The tenant's orders — the same set the parcels are the tenant's from.</param>
    public static IQueryable<DhlParcel> WithAGap(this IQueryable<DhlParcel> parcels, IQueryable<TrackedOrder> orders)
    {
        var expectedBy = TrackedOrder.ExpectedDoorAmountExpression;
        return parcels.Where(p =>
            orders.Any(o => o.DhlParcelId == p.Id)
            && !orders.Where(o => o.DhlParcelId == p.Id).Select(expectedBy).Any(amount => amount == null)
            && orders.Where(o => o.DhlParcelId == p.Id).Select(expectedBy).Sum() != p.DoorAmount
        );
    }
}
