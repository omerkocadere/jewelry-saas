using KuyumSmart.Application.OrderTracking.Common;
using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Application.OrderTracking.Orders.CancelTrackedOrder;

/// <summary>
/// Cancels an order of either channel, and says why: <paramref name="Reason"/> is one of the tenant's own list, and the
/// optional <paramref name="Note"/> is free text beside it. A web order stays cancelled whatever the next sync says; the
/// web shop is not told — it is cancelled there too, by hand.
/// </summary>
public sealed record CancelTrackedOrderCommand(int Id, string Reason, string? Note = null) : ICommand, ITenantScoped;

internal sealed class CancelTrackedOrderCommandHandler(
    IApplicationDbContext context,
    ILocalizer localizer,
    TimeProvider timeProvider
) : ICommandHandler<CancelTrackedOrderCommand>
{
    public async Task<Result> Handle(CancelTrackedOrderCommand request, CancellationToken cancellationToken)
    {
        var order = await context.TrackedOrders.FirstOrDefaultAsync(o => o.Id == request.Id, cancellationToken);
        if (order is null)
            return Result.Failure(OrderTrackingErrors.OrderNotFound);

        var now = timeProvider.GetUtcNow();
        var listed = await CancelReasons.ResolveAsync(context, localizer, request.Reason, cancellationToken);
        if (listed.IsFailure)
            return Result.Failure(listed.Error);

        var cancelled = order.Cancel(now, listed.Value, request.Note);
        if (cancelled.IsFailure)
            return cancelled;

        // A cancelled order was no purchase, whichever channel it came by: the customer's typed orders after it count
        // without it, and the next one typed takes the number after them. A web order keeps the web shop's own count.
        await CustomerHistory.RecountAroundAsync(context, order, cancellationToken);

        // A cancelled order's address was maybe a slip — the customer keeps the door they had. A web order has no
        // WhatsApp record to give an address back to.
        if (
            order is { IsManual: true, CustomerId: { } id }
            && await context.WhatsAppCustomers.FirstOrDefaultAsync(c => c.Id == id, cancellationToken) is { } customer
        )
            await WhatsAppCustomers.GiveBackAddressAsync(context, customer, order, cancellationToken);

        await context.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}
