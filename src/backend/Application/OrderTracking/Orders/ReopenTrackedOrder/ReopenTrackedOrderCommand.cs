using KuyumSmart.Application.OrderTracking.Common;
using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Application.OrderTracking.Orders.ReopenTrackedOrder;

/// <summary>
/// "Siparişi geri aç": a cancel taken back, either channel — by mistake, or because ikas has sent the parcel after all.
/// The order stands where it would have stood never cancelled (<see cref="TrackedOrder.Reopen"/>); it counts as a
/// purchase of its customer again — a web order's too, in the typed orders after it — and a typed one offers them its
/// door back. Not one ikas cancelled too.
/// </summary>
public sealed record ReopenTrackedOrderCommand(int Id) : ICommand, ITenantScoped;

internal sealed class ReopenTrackedOrderCommandHandler(IApplicationDbContext context, TimeProvider timeProvider)
    : ICommandHandler<ReopenTrackedOrderCommand>
{
    public async Task<Result> Handle(ReopenTrackedOrderCommand request, CancellationToken cancellationToken)
    {
        var order = await context.TrackedOrders.FirstOrDefaultAsync(o => o.Id == request.Id, cancellationToken);
        if (order is null)
            return Result.Failure(OrderTrackingErrors.OrderNotFound);

        var reopened = order.Reopen(timeProvider.GetUtcNow());
        if (reopened.IsFailure)
            return reopened;

        // A reopened order is a purchase again, whichever channel it came by: the customer's typed orders count it.
        await CustomerHistory.RecountAroundAsync(context, order, cancellationToken);

        // The door the cancel gave back is the order's again — unless the customer has since given a newer one. A web
        // order has no WhatsApp record to give an address to.
        if (
            order is { IsManual: true, CustomerId: { } id }
            && await context.WhatsAppCustomers.FirstOrDefaultAsync(c => c.Id == id, cancellationToken) is { } customer
        )
            customer.TakeAddressOf(order);

        await context.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}
