using KuyumSmart.Application.Common.Interfaces.OrderTracking;
using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Application.OrderTracking.Orders.RecordShipment;

/// <summary>
/// "Kargo bilgisi": an order's parcel as the tenant handed it to the carrier — the carrier, the tracking number, the days it
/// left and arrived, or came back. On a web order a change marks it "Güncellendi"; ikas then fills only the parcel fields
/// left empty. The day it leaves is any day up to today, even one before the order was typed; a parcel saved with nothing
/// in it is "Kargo bilgisini kaldır" — the order goes back to where it stood before its parcel. Every save takes its turn
/// with the tenant's DHL writes (<see cref="IDhlWriteLock"/>): an upload that ties the order at the same moment is
/// never written over, and a save never meets the parcel the upload put there.
/// </summary>
public sealed record RecordTrackedOrderShipmentCommand(
    int OrderId,
    string? Carrier,
    string? TrackingNumber,
    DateOnly? ShippedOn,
    DateOnly? DeliveredOn,
    DateOnly? ReturnedOn = null
) : ICommand, ITenantScoped;

internal sealed class RecordTrackedOrderShipmentCommandHandler(
    IApplicationDbContext context,
    TimeProvider timeProvider,
    IDhlWriteLock writeLock
) : ICommandHandler<RecordTrackedOrderShipmentCommand>
{
    public async Task<Result> Handle(RecordTrackedOrderShipmentCommand request, CancellationToken cancellationToken) =>
        // The lock before the order is read, as a delete does: an order read first could miss the parcel a tie put on it
        // in the meantime, and the save would write over it (or take it off, against CK_TrackedOrders_DhlParcel).
        await context.ExecuteInTransactionAsync(
            async ct =>
                await writeLock.TryTakeAsync(ct)
                    ? await RecordAsync(request, ct)
                    : Result.Failure(OrderTrackingErrors.DhlBusy),
            cancellationToken
        );

    private async Task<Result> RecordAsync(
        RecordTrackedOrderShipmentCommand request,
        CancellationToken cancellationToken
    )
    {
        var order = await context.TrackedOrders.FirstOrDefaultAsync(o => o.Id == request.OrderId, cancellationToken);
        if (order is null)
            return Result.Failure(OrderTrackingErrors.OrderNotFound);

        // The dialog has no link box: a web order's link from ikas stays while the tracking number it belongs to does.
        var number = string.IsNullOrWhiteSpace(request.TrackingNumber) ? null : request.TrackingNumber.Trim();
        var recorded = order.RecordShipment(
            new OrderShipment(
                request.Carrier,
                request.TrackingNumber,
                TrackingLink: number == order.TrackingNumber ? order.TrackingLink : null,
                At(request.ShippedOn, order.ShippedAt),
                At(request.DeliveredOn, order.DeliveredAt),
                At(request.ReturnedOn, order.ReturnedAt)
            ),
            timeProvider.GetUtcNow()
        );
        if (recorded.IsFailure)
            return recorded;

        await context.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }

    /// <summary>
    /// The dialog's day as an instant: the one stored when the day is the same — ikas's "14:37", which a day cannot
    /// carry — so a day left as it was changes nothing; the tenant's midnight for a day set anew.
    /// </summary>
    private static DateTimeOffset? At(DateOnly? day, DateTimeOffset? stored)
    {
        if (day is not { } picked)
            return null;
        return stored is { } at && at.TenantDay() == picked ? at : picked.AtTenantMidnight();
    }
}
