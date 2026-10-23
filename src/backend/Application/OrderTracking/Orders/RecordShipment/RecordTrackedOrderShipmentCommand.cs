using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Application.OrderTracking.Orders.RecordShipment;

/// <summary>
/// The parcel of an order typed in the panel, as the shop handed it to the carrier: the carrier, the tracking number, the
/// days it left and arrived — or came back. A web order's parcel comes from the web shop.
/// </summary>
public sealed record RecordTrackedOrderShipmentCommand(
    int OrderId,
    string? Carrier,
    string? TrackingNumber,
    DateOnly? ShippedOn,
    DateOnly? DeliveredOn,
    DateOnly? ReturnedOn = null
) : ICommand, ITenantScoped;

internal sealed class RecordTrackedOrderShipmentCommandHandler(IApplicationDbContext context, TimeProvider timeProvider)
    : ICommandHandler<RecordTrackedOrderShipmentCommand>
{
    public async Task<Result> Handle(RecordTrackedOrderShipmentCommand request, CancellationToken cancellationToken)
    {
        var order = await context.TrackedOrders.FirstOrDefaultAsync(o => o.Id == request.OrderId, cancellationToken);
        if (order is null)
            return Result.Failure(OrderTrackingErrors.OrderNotFound);

        var recorded = order.RecordShipment(
            new OrderShipment(
                request.Carrier,
                request.TrackingNumber,
                TrackingLink: null,
                request.ShippedOn?.AtShopMidnight(),
                request.DeliveredOn?.AtShopMidnight(),
                request.ReturnedOn?.AtShopMidnight()
            ),
            timeProvider.GetUtcNow()
        );
        if (recorded.IsFailure)
            return recorded;

        await context.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}
