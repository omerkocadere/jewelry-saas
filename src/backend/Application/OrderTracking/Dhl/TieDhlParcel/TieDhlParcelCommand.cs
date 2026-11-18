using KuyumSmart.Application.Common.Interfaces.OrderTracking;
using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Application.OrderTracking.Dhl.TieDhlParcel;

/// <summary>
/// A person ties a parcel to its orders ("Eşleştir"): one, or the several of one customer sent in one box. A parcel already
/// tied is first taken off its current orders, and each of those goes back to where it stood before the parcel; each new
/// order then takes the parcel's number, days and DHL's sentence, and the parcel waits no longer.
/// </summary>
/// <param name="OrderIds">One to ten orders of the tenant's, none holding another parcel.</param>
/// <param name="TakeDhlAmount">
/// Sets the order's amount left to collect (<see cref="TrackedOrder.RemainingCollection"/>) to what DHL collected at the
/// door — for exactly one order, a WhatsApp order paid by bank transfer, the only kind that has one.
/// </param>
public sealed record TieDhlParcelCommand(int ParcelId, IReadOnlyList<int> OrderIds, bool TakeDhlAmount)
    : ICommand,
        ITenantScoped;

internal sealed class TieDhlParcelCommandHandler(
    IApplicationDbContext context,
    TimeProvider timeProvider,
    IDhlWriteLock writeLock
) : ICommandHandler<TieDhlParcelCommand>
{
    public async Task<Result> Handle(TieDhlParcelCommand request, CancellationToken cancellationToken)
    {
        if (!await DhlSwitch.IsOnAsync(context, cancellationToken))
            return Result.Failure(OrderTrackingErrors.DhlOff);

        // One DHL write of the tenant at a time, the lock before anything is read: two ties to one free order, a tie and an
        // upload, a tie and an untie would each read the other's old state and could leave a parcel tied with no order.
        return await context.ExecuteInTransactionAsync(
            async ct =>
                await writeLock.TryTakeAsync(ct)
                    ? await TieAsync(request, ct)
                    : Result.Failure(OrderTrackingErrors.DhlBusy),
            cancellationToken
        );
    }

    private async Task<Result> TieAsync(TieDhlParcelCommand request, CancellationToken cancellationToken)
    {
        var parcel = await context.DhlParcels.FirstOrDefaultAsync(p => p.Id == request.ParcelId, cancellationToken);
        if (parcel is null)
            return Result.Failure(OrderTrackingErrors.DhlParcelNotFound);

        // The tenant filter reads only the tenant's orders, so an id that is another's is as missing as one that never was.
        var ids = request.OrderIds.Distinct().ToList();
        var orders = await context.TrackedOrders.Where(o => ids.Contains(o.Id)).ToListAsync(cancellationToken);
        if (orders.Count != ids.Count)
            return Result.Failure(OrderTrackingErrors.OrderNotFound);
        if (orders.Any(o => o.DhlParcelId is { } held && held != parcel.Id))
            return Result.Failure(OrderTrackingErrors.DhlOrderHasParcel);
        if (
            request.TakeDhlAmount
            && orders is not [{ Channel: OrderChannel.WhatsApp, PaymentMethod: OrderPaymentMethod.BankTransfer }]
        )
            return Result.Failure(OrderTrackingErrors.DhlTakeAmountNeedsOneTransfer);

        var now = timeProvider.GetUtcNow();

        // The parcel leaves the orders it was tied to that are not among the chosen: each goes back as DropDhlParcel
        // says. A chosen order that holds it already is only updated below, which leaves no drop and take in its history.
        var previous = await context
            .TrackedOrders.Where(o => o.DhlParcelId == parcel.Id && !ids.Contains(o.Id))
            .ToListAsync(cancellationToken);
        foreach (var order in previous)
        {
            // Each holds this parcel, so none is refused.
            if (order.DropDhlParcel(now) is { IsFailure: true } dropped)
                return dropped;
        }

        var state = DhlParcelStates.Of(parcel);
        foreach (var order in orders)
        {
            if (order.TakeDhlParcel(parcel.Id, state, now) is { IsFailure: true } taken)
                return taken;
        }

        // The remainder: what DHL collected at the door is what was left to collect. The order refuses a figure above
        // its total, and then nothing is saved.
        if (
            request.TakeDhlAmount
            && orders[0].SetRemainingCollection(parcel.DoorAmount, now) is { IsFailure: true } refused
        )
            return refused;

        parcel.Tied();
        await context.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}
