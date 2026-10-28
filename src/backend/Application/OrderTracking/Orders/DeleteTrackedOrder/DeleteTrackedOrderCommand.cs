using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Application.OrderTracking.Orders.DeleteTrackedOrder;

/// <summary>
/// "Siparişi sil": a WhatsApp order opened by mistake, gone for good with its pieces, calls and history. Only once it is
/// cancelled, and only when no resend or repair was made from it. The customer record stays — it may then be deleted on
/// its own. The order's number is not given out again.
/// </summary>
public sealed record DeleteTrackedOrderCommand(int Id) : ICommand, ITenantScoped;

internal sealed class DeleteTrackedOrderCommandHandler(IApplicationDbContext context)
    : ICommandHandler<DeleteTrackedOrderCommand>
{
    public async Task<Result> Handle(DeleteTrackedOrderCommand request, CancellationToken cancellationToken)
    {
        var order = await context.TrackedOrders.FirstOrDefaultAsync(o => o.Id == request.Id, cancellationToken);
        if (order is null)
            return Result.Failure(OrderTrackingErrors.OrderNotFound);
        if (order.CanDelete() is { IsFailure: true } refused)
            return refused;
        if (await context.TrackedOrders.AnyAsync(o => o.SourceOrderId == order.Id, cancellationToken))
            return Result.Failure(OrderTrackingErrors.HasCopies);

        // A cancelled order counts for no one after it: nothing to count again.
        context.TrackedOrders.Remove(order);
        await context.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}
