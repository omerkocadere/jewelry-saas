using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Application.OrderTracking.Orders.CancelTrackedOrder;

/// <summary>Cancels an order typed in the panel. A web order is cancelled in the web shop, and the sync brings it here.</summary>
public sealed record CancelTrackedOrderCommand(int Id) : ICommand, ITenantScoped;

internal sealed class CancelTrackedOrderCommandHandler(IApplicationDbContext context, TimeProvider timeProvider)
    : ICommandHandler<CancelTrackedOrderCommand>
{
    public async Task<Result> Handle(CancelTrackedOrderCommand request, CancellationToken cancellationToken)
    {
        var order = await context.TrackedOrders.FirstOrDefaultAsync(o => o.Id == request.Id, cancellationToken);
        if (order is null)
            return Result.Failure(OrderTrackingErrors.OrderNotFound);

        var cancelled = order.Cancel(timeProvider.GetUtcNow());
        if (cancelled.IsFailure)
            return cancelled;

        await context.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}
