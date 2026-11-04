using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Application.OrderTracking.Dhl;

/// <summary>The orders offered for waiting parcels, read for several parcels at once.</summary>
internal static class DhlSuggestions
{
    /// <summary>
    /// How many days before its ship day an order may have been placed and still be offered for a parcel. The rules
    /// themselves set no lower bound (<see cref="DhlMatching.Suggest"/>), and an order never closed would otherwise reach
    /// back for ever; a customer's order waits months, not years, for its parcel, and 120 is twice the window an order
    /// may tie by itself (60).
    /// </summary>
    public const int WindowDays = 120;

    /// <summary>
    /// The best <paramref name="take"/> offers for each parcel, by the parcel's id (a parcel nothing fits has an empty
    /// list). The candidates — the tenant's orders without a parcel, not cancelled, placed from the window before the
    /// earliest ship day to the latest — are read once, whatever the number of parcels, and each parcel is offered those
    /// within its own window.
    /// </summary>
    public static async Task<Dictionary<int, IReadOnlyList<DhlSuggestionDto>>> ForAsync(
        IApplicationDbContext context,
        IReadOnlyList<DhlParcel> parcels,
        int take,
        CancellationToken cancellationToken
    )
    {
        var offers = new Dictionary<int, IReadOnlyList<DhlSuggestionDto>>();
        if (parcels.Count == 0)
            return offers;

        var from = parcels.Min(p => p.ShippedOn).AddDays(-WindowDays).AtTenantMidnight();
        var until = parcels.Max(p => p.ShippedOn).AddDays(1).AtTenantMidnight();
        // Only the columns a candidate is compared by: a window of a tenant's orders is thousands of rows, and whole ones
        // carry their address, notes and search keys.
        var rows = await context
            .TrackedOrders.AsNoTracking()
            .Where(o =>
                o.DhlParcelId == null
                && o.Status != TrackedOrderStatus.Cancelled
                && o.OrderedAt >= from
                && o.OrderedAt < until
            )
            .Select(o => new
            {
                o.Id,
                o.Number,
                o.Channel,
                o.Status,
                o.OrderedAt,
                o.CustomerName,
                o.City,
                o.PaymentMethod,
                o.RemainingCollection,
                o.Total,
                o.TrackingNumber,
            })
            .ToListAsync(cancellationToken);
        var candidates = rows.Select(o => new MatchCandidate(
                o.Id,
                o.Number,
                o.Channel,
                o.Status,
                o.OrderedAt.TenantDay(),
                o.CustomerName,
                o.City,
                o.PaymentMethod,
                TrackedOrder.ExpectedDoorAmountOf(o.PaymentMethod, o.Total, o.RemainingCollection),
                o.Total,
                o.TrackingNumber,
                HoldsParcel: false
            ))
            .ToList();

        foreach (var parcel in parcels)
        {
            var earliest = parcel.ShippedOn.AddDays(-WindowDays);
            var within = candidates.Where(c => c.OrderedOn >= earliest).ToList();
            offers[parcel.Id] = [.. DhlMatching.Suggest(DhlParcelStates.DataOf(parcel), within, take).Select(ToDto)];
        }
        return offers;
    }

    private static DhlSuggestionDto ToDto(DhlSuggestion suggestion) =>
        new(
            [
                .. suggestion.Orders.Select(c => new DhlSuggestedOrderDto(
                    c.OrderId,
                    c.Number,
                    c.CustomerName,
                    c.City,
                    c.OrderedOn,
                    c.Channel,
                    c.PaymentMethod,
                    c.ExpectedDoorAmount,
                    c.Total,
                    // A WhatsApp order moves past Open only by a person's hand — no order offered holds DHL's parcel.
                    c.Channel == OrderChannel.WhatsApp
                        && c.Status is not (TrackedOrderStatus.Open or TrackedOrderStatus.Cancelled)
                )),
            ],
            suggestion.Name,
            suggestion.CityAgrees,
            suggestion.AmountAgrees,
            suggestion.OrdersAmount,
            suggestion.Rivals
        );
}
