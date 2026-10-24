using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Application.OrderTracking.Common;

/// <summary>
/// What a customer's orders say about them: their WhatsApp orders by the record they point at
/// (<see cref="TrackedOrder.CustomerId"/>), and their web orders — the web shop's customers have no record — by the phone
/// and folded name (<see cref="TrackedOrder.CustomerKey"/>).
/// </summary>
public static class CustomerHistory
{
    /// <summary>
    /// The customer's WhatsApp purchases — a resend or a repair is no new purchase, and a cancelled order was none. A web
    /// order's count is the web shop's own, which knows nothing of these. None for a customer not recorded yet.
    /// </summary>
    public static Task<int> NewSalesBeforeAsync(
        IApplicationDbContext context,
        int? customerId,
        int? exceptOrderId,
        CancellationToken cancellationToken
    ) =>
        customerId is not { } id
            ? Task.FromResult(0)
            : context.TrackedOrders.CountAsync(
                o =>
                    o.CustomerId == id
                    && o.Id != exceptOrderId
                    && o.Kind == OrderKind.NewSale
                    && o.Status != TrackedOrderStatus.Cancelled,
                cancellationToken
            );

    /// <summary>
    /// How many of the customer's other orders came back — either channel: their WhatsApp orders by the record, and web
    /// orders by the phone and folded name.
    /// </summary>
    public static Task<int> ReturnsAsync(
        IApplicationDbContext context,
        int? customerId,
        string customerKey,
        int? exceptOrderId,
        CancellationToken cancellationToken
    ) =>
        context
            .TrackedOrders.Where(o =>
                o.Id != exceptOrderId
                && o.Status == TrackedOrderStatus.Returned
                && (
                    (customerId != null && o.CustomerId == customerId)
                    // An order saved before customers had keys belongs to no customer — not to every other key-less one.
                    || (customerKey != "" && o.Channel == OrderChannel.Web && o.CustomerKey == customerKey)
                )
            )
            .CountAsync(cancellationToken);

    /// <summary>How many other WhatsApp orders the customer has, any state — what moves with them when set right.</summary>
    public static Task<int> OtherOrdersAsync(
        IApplicationDbContext context,
        int? customerId,
        int exceptOrderId,
        CancellationToken cancellationToken
    ) =>
        customerId is not { } id
            ? Task.FromResult(0)
            : context.TrackedOrders.CountAsync(o => o.CustomerId == id && o.Id != exceptOrderId, cancellationToken);

    /// <summary>
    /// A customer's WhatsApp orders counted again, oldest first, as each was counted when it came: a new sale is the
    /// next purchase, a cancelled one was the next when it came and moves no one after it, a resend or a repair is the
    /// purchase before it.
    /// </summary>
    public static void Recount(IEnumerable<TrackedOrder> orders)
    {
        var purchases = 0;
        foreach (var order in orders.OrderBy(o => o.OrderedAt).ThenBy(o => o.Id))
        {
            if (order.Kind != OrderKind.NewSale)
                order.CountAs(purchases);
            else if (order.Status == TrackedOrderStatus.Cancelled)
                order.CountAs(purchases + 1);
            else
                order.CountAs(++purchases);
        }
    }
}
