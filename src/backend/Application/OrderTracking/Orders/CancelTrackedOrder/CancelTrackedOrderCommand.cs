using KuyumSmart.Application.OrderTracking.Common;
using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Application.OrderTracking.Orders.CancelTrackedOrder;

/// <summary>
/// Cancels an order of either channel. A web order stays cancelled whatever the next sync says; the web shop is not told —
/// it is cancelled there too, by hand.
/// </summary>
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

        // A web order's count is the web shop's, and it has no WhatsApp record to count again or give an address back to.
        if (order.IsManual)
        {
            // A cancelled sale was no purchase: the customer's later orders count without it, and the next one typed
            // takes the number after them.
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
                && await context.WhatsAppCustomers.FirstOrDefaultAsync(c => c.Id == id, cancellationToken)
                    is { } customer
            )
                await WhatsAppCustomers.GiveBackAddressAsync(context, customer, order, cancellationToken);
        }

        await context.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}
