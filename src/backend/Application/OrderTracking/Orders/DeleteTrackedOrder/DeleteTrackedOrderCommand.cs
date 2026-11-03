using KuyumSmart.Application.Common.Interfaces.OrderTracking;
using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Application.OrderTracking.Orders.DeleteTrackedOrder;

/// <summary>
/// "Siparişi sil": a WhatsApp order opened by mistake, gone for good with its pieces, calls and history. Only once it is
/// cancelled, and only when no resend or repair was made from it. The customer record stays — it may then be deleted on
/// its own. The order's number is not given out again. A DHL parcel it holds goes back to waiting for a person, the delete
/// taking its turn with the tenant's other DHL writes (<see cref="IDhlWriteLock"/>).
/// </summary>
public sealed record DeleteTrackedOrderCommand(int Id) : ICommand, ITenantScoped;

internal sealed class DeleteTrackedOrderCommandHandler(
    IApplicationDbContext context,
    TimeProvider timeProvider,
    IDhlWriteLock writeLock
) : ICommandHandler<DeleteTrackedOrderCommand>
{
    public async Task<Result> Handle(DeleteTrackedOrderCommand request, CancellationToken cancellationToken)
    {
        // An order with no DHL parcel is deleted as ever, never waiting on DHL.
        if (await DeleteAsync(request, holdsTheLock: false, cancellationToken) is { } done)
            return done;

        // It holds a parcel: the delete is one of the writers of DhlParcelId, and waits its turn with the tenant's
        // uploads, ties and untyings. The order is read again once the lock is held — a tie or untie ahead of it may have
        // changed which parcel it holds, or none.
        return await context.ExecuteInTransactionAsync(
            async ct =>
                await writeLock.TryTakeAsync(ct)
                    ? (await DeleteAsync(request, holdsTheLock: true, ct))!
                    : Result.Failure(OrderTrackingErrors.DhlBusy),
            cancellationToken
        );
    }

    /// <summary>
    /// The delete — or null when the order holds a DHL parcel and the DHL lock is not held: the caller takes it and asks
    /// again, and nothing has been changed.
    /// </summary>
    private async Task<Result?> DeleteAsync(
        DeleteTrackedOrderCommand request,
        bool holdsTheLock,
        CancellationToken cancellationToken
    )
    {
        var order = await context.TrackedOrders.FirstOrDefaultAsync(o => o.Id == request.Id, cancellationToken);
        if (order is null)
            return Result.Failure(OrderTrackingErrors.OrderNotFound);
        if (order.CanDelete() is { IsFailure: true } refused)
            return refused;
        if (await context.TrackedOrders.AnyAsync(o => o.SourceOrderId == order.Id, cancellationToken))
            return Result.Failure(OrderTrackingErrors.HasCopies);

        // A cancelled order may hold a DHL parcel (the export tied it, or a person did, after the cancel). Gone with its
        // order, the parcel would stay marked tied with no order holding it, and leave the waiting list for ever: it comes
        // off the order first, and waits for a person unless another order of the box still holds it.
        if (order.DhlParcelId is { } parcelId)
        {
            if (!holdsTheLock)
                return null;

            // Cannot fail: the order holds a parcel.
            order.DropDhlParcel(timeProvider.GetUtcNow());
            if (!await context.TrackedOrders.AnyAsync(o => o.DhlParcelId == parcelId && o.Id != order.Id, cancellationToken))
                (await context.DhlParcels.FirstOrDefaultAsync(p => p.Id == parcelId, cancellationToken))?.Untied();
        }

        // A cancelled order counts for no one after it: nothing to count again.
        context.TrackedOrders.Remove(order);
        await context.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}
