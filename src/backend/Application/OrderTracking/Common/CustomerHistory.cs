using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Application.OrderTracking.Common;

/// <summary>
/// A customer's earlier orders, read from the orders themselves by <see cref="TrackedOrder.CustomerKey"/> — no customer
/// table: everything asked of a customer is on their orders.
/// </summary>
public static class CustomerHistory
{
    /// <summary>
    /// The customer's WhatsApp purchases before this one — a resend or a repair is no new purchase, and a cancelled
    /// order was none. A web order's count is the web shop's own, which knows nothing of these.
    /// </summary>
    public static Task<int> NewSalesBeforeAsync(
        IApplicationDbContext context,
        string customerKey,
        int? exceptOrderId,
        CancellationToken cancellationToken
    ) =>
        WhatsAppOrdersOf(context, customerKey, exceptOrderId)
            .CountAsync(
                o => o.Kind == OrderKind.NewSale && o.Status != TrackedOrderStatus.Cancelled,
                cancellationToken
            );

    /// <summary>How many of the customer's other orders came back — either channel: a return is a return.</summary>
    public static Task<int> ReturnsAsync(
        IApplicationDbContext context,
        string customerKey,
        int? exceptOrderId,
        CancellationToken cancellationToken
    ) =>
        OrdersOf(context, customerKey, exceptOrderId)
            .CountAsync(o => o.Status == TrackedOrderStatus.Returned, cancellationToken);

    /// <summary>How many other WhatsApp orders the customer has (<see cref="WhatsAppOrdersOf"/>).</summary>
    public static Task<int> OtherOrdersAsync(
        IApplicationDbContext context,
        string customerKey,
        int exceptOrderId,
        CancellationToken cancellationToken
    ) => WhatsAppOrdersOf(context, customerKey, exceptOrderId).CountAsync(cancellationToken);

    /// <summary>
    /// The customer's other WhatsApp orders, any state — what moves with them when their name or phone is set right. A
    /// web order is the web shop's.
    /// </summary>
    public static IQueryable<TrackedOrder> WhatsAppOrdersOf(
        IApplicationDbContext context,
        string customerKey,
        int? exceptOrderId
    ) => OrdersOf(context, customerKey, exceptOrderId).Where(o => o.Channel == OrderChannel.WhatsApp);

    private static IQueryable<TrackedOrder> OrdersOf(
        IApplicationDbContext context,
        string customerKey,
        int? exceptOrderId
    ) =>
        // An order saved before customers had keys belongs to no customer — not to every other key-less one.
        customerKey.Length == 0
            ? context.TrackedOrders.Where(_ => false)
            : context.TrackedOrders.Where(o => o.CustomerKey == customerKey && o.Id != exceptOrderId);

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
