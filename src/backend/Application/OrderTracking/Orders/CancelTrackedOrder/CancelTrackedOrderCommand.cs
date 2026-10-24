using KuyumSmart.Application.OrderTracking.Common;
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

        // A cancelled sale was no purchase: the customer's later orders count without it, and the next one typed takes
        // the number after them.
        if (order.Kind == OrderKind.NewSale)
        {
            List<TrackedOrder> others = order.CustomerId is { } customerId
                ? await WhatsAppCustomers
                    .OrdersOf(context, customerId)
                    .Where(o => o.Id != order.Id)
                    .ToListAsync(cancellationToken)
                : [];
            CustomerHistory.Recount([order, .. others]);
        }

        // A cancelled order's address was maybe a slip — the customer keeps the door they had.
        if (
            order.CustomerId is { } id
            && await context.WhatsAppCustomers.FirstOrDefaultAsync(c => c.Id == id, cancellationToken) is { } customer
        )
            await WhatsAppCustomers.GiveBackAddressAsync(context, customer, order, cancellationToken);

        await context.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}
