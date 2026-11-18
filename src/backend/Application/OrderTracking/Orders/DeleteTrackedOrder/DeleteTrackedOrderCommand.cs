using KuyumSmart.Application.Common.Interfaces.OrderTracking;
using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Application.OrderTracking.Orders.DeleteTrackedOrder;

/// <summary>
/// "Siparişi sil": a WhatsApp order opened by mistake, gone for good with its pieces, calls and history. Only once it is
/// cancelled, and only when no resend or repair was made from it. The customer record stays — it may then be deleted on
/// its own. The order's number is not given out again. A DHL parcel it holds goes back to waiting for a person, every delete
/// takes its turn with the tenant's DHL writes (<see cref="IDhlWriteLock"/>).
/// </summary>
public sealed record DeleteTrackedOrderCommand(int Id) : ICommand, ITenantScoped;

internal sealed class DeleteTrackedOrderCommandHandler(
    IApplicationDbContext context,
    TimeProvider timeProvider,
    IDhlWriteLock writeLock
) : ICommandHandler<DeleteTrackedOrderCommand>
{
    public async Task<Result> Handle(DeleteTrackedOrderCommand request, CancellationToken cancellationToken) =>
        // Every delete takes its turn behind the tenant's DHL writes (uploads, ties, untyings), the lock before the order
        // is read: only a cancelled order is deleted, which is rare, and a person may tie a cancelled order by hand — a
        // delete that read the order first could miss the parcel a tie put on it in the meantime.
        await context.ExecuteInTransactionAsync(
            async ct =>
                await writeLock.TryTakeAsync(ct)
                    ? await DeleteAsync(request, ct)
                    : Result.Failure(OrderTrackingErrors.DhlBusy),
            cancellationToken
        );

    private async Task<Result> DeleteAsync(DeleteTrackedOrderCommand request, CancellationToken cancellationToken)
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
            // Cannot fail: the order holds a parcel.
            order.DropDhlParcel(timeProvider.GetUtcNow());
            if (
                !await context.TrackedOrders.AnyAsync(
                    o => o.DhlParcelId == parcelId && o.Id != order.Id,
                    cancellationToken
                )
            )
                (await context.DhlParcels.FirstOrDefaultAsync(p => p.Id == parcelId, cancellationToken))?.Untied();
        }

        // A cancelled order counts for no one after it: nothing to count again.
        context.TrackedOrders.Remove(order);
        await context.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}
