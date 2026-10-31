using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Application.OrderTracking.Common;

/// <summary>
/// What a customer's orders say about them — one customer, one way to find their orders, whichever channel they came by:
/// their WhatsApp orders by the record they point at (<see cref="TrackedOrder.CustomerId"/>), and their web orders — the
/// web shop's customers have no record — by the phone and folded name (<see cref="TrackedOrder.CustomerKey"/>).
/// </summary>
public static class CustomerHistory
{
    /// <summary>
    /// The customer's orders of both channels, any state. The one place that says whose an order is: the purchases, the
    /// returns and the recount all read through it. A web order joins them by a key that names a person
    /// (<see cref="TrackedOrder.KeyNamesAPerson"/>): not by a name alone, and not by no key — an order saved before
    /// customers had keys belongs to no customer, not to every other key-less one.
    /// </summary>
    public static IQueryable<TrackedOrder> OrdersOf(
        IApplicationDbContext context,
        int? customerId,
        string customerKey
    )
    {
        var byKey = TrackedOrder.KeyNamesAPerson(customerKey);
        return context.TrackedOrders.Where(o =>
            (customerId != null && o.CustomerId == customerId)
            || (byKey && o.Channel == OrderChannel.Web && o.CustomerKey == customerKey)
        );
    }

    /// <summary>
    /// How many orders the customer placed (<see cref="TrackedOrder.CountsAsPurchase"/>) — web and WhatsApp, a resend
    /// after a return among them. None for a customer nothing is known of yet.
    /// </summary>
    public static Task<int> PurchasesAsync(
        IApplicationDbContext context,
        int? customerId,
        string customerKey,
        CancellationToken cancellationToken
    ) => OrdersOf(context, customerId, customerKey).Where(TrackedOrder.CountsAsPurchase).CountAsync(cancellationToken);

    /// <summary>How many of the customer's other orders came back, either channel.</summary>
    public static Task<int> ReturnsAsync(
        IApplicationDbContext context,
        int? customerId,
        string customerKey,
        int? exceptOrderId,
        CancellationToken cancellationToken
    ) =>
        OrdersOf(context, customerId, customerKey)
            .Where(o => o.Id != exceptOrderId && o.Status == TrackedOrderStatus.Returned)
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
            : WhatsAppCustomers.OrdersOf(context, id).CountAsync(o => o.Id != exceptOrderId, cancellationToken);

    /// <summary>
    /// An order just cancelled, or reopened: its customer's purchases counted again with it among them — a cancelled
    /// order was no purchase, a reopened one is again. A repair is none either way. A web order has no record, so its
    /// cancel moves the typed orders of the customer of its phone and name (<see cref="RecountKeysAsync"/>).
    /// </summary>
    public static async Task RecountAroundAsync(
        IApplicationDbContext context,
        TrackedOrder order,
        CancellationToken cancellationToken
    )
    {
        if (order.Kind == OrderKind.Repair)
            return;
        if (order.Channel == OrderChannel.Web)
        {
            await RecountKeysAsync(context, [order.CustomerKey], cancellationToken);
            return;
        }

        List<TrackedOrder> others = order.CustomerId is { } customerId
            ? await WhatsAppCustomers
                .OrdersOf(context, customerId)
                .Where(o => o.Id != order.Id)
                .ToListAsync(cancellationToken)
            : [];
        await RecountAsync(context, [order, .. others], order.CustomerKey, cancellationToken);
    }

    /// <summary>
    /// A customer's WhatsApp orders, as the caller holds them, counted again with their web orders among the purchases
    /// (<see cref="Recount"/>). The web orders are read by <paramref name="customerKey"/>, tracked, so one the caller
    /// changed and has not saved is read as changed.
    /// </summary>
    public static async Task RecountAsync(
        IApplicationDbContext context,
        IEnumerable<TrackedOrder> theirs,
        string customerKey,
        CancellationToken cancellationToken
    )
    {
        var web = TrackedOrder.KeyNamesAPerson(customerKey)
            ? await WebOrdersOf(context, customerKey).ToListAsync(cancellationToken)
            : [];
        Recount(theirs.Concat(web).Distinct());
    }

    /// <summary>
    /// The WhatsApp orders of whoever the keys name, counted again — for a change that comes from the web side: ikas
    /// cancelled an order, or one came in or moved to another customer, and the typed orders after it are a number
    /// off. A key no WhatsApp record holds has no typed order to recount, and costs one lookup.
    /// </summary>
    public static async Task RecountKeysAsync(
        IApplicationDbContext context,
        IReadOnlyCollection<string> keys,
        CancellationToken cancellationToken
    )
    {
        var wanted = keys.Where(TrackedOrder.KeyNamesAPerson).Distinct(StringComparer.Ordinal).ToList();
        if (wanted.Count == 0)
            return;

        var records = await context
            .WhatsAppCustomers.Where(c => wanted.Contains(c.Key))
            .Select(c => new { c.Id, c.Key })
            .ToListAsync(cancellationToken);
        foreach (var batch in records.Chunk(500))
        {
            var ids = batch.Select(r => (int?)r.Id).ToList();
            var batchKeys = batch.Select(r => r.Key).ToList();
            var typed = (
                await context.TrackedOrders.Where(o => ids.Contains(o.CustomerId)).ToListAsync(cancellationToken)
            ).ToLookup(o => o.CustomerId!.Value);
            var web = (
                await context
                    .TrackedOrders.Where(o => o.Channel == OrderChannel.Web && batchKeys.Contains(o.CustomerKey))
                    .ToListAsync(cancellationToken)
            ).ToLookup(o => o.CustomerKey, StringComparer.Ordinal);
            foreach (var record in batch)
                Recount(typed[record.Id].Concat(web[record.Key]));
        }
    }

    private static IQueryable<TrackedOrder> WebOrdersOf(IApplicationDbContext context, string customerKey) =>
        context.TrackedOrders.Where(o => o.Channel == OrderChannel.Web && o.CustomerKey == customerKey);

    /// <summary>
    /// A customer's orders counted again, oldest first, as each was counted when it came: an order is the next purchase
    /// (<see cref="TrackedOrder.CountsAsPurchase"/> — a resend after a return too), a cancelled one was the next when it
    /// came and moves no one after it, a repair is the purchase before it. A web order only takes its place among the
    /// purchases: the count on it is the web shop's own, which knows the orders from before the import.
    /// </summary>
    public static void Recount(IEnumerable<TrackedOrder> orders)
    {
        var purchases = 0;
        foreach (var order in orders.OrderBy(o => o.OrderedAt).ThenBy(o => o.Id))
        {
            var cancelled = order.Status == TrackedOrderStatus.Cancelled;
            if (order.Channel == OrderChannel.Web)
            {
                if (!cancelled)
                    purchases++;
            }
            else if (order.Kind == OrderKind.Repair)
                order.CountAs(purchases);
            else if (cancelled)
                order.CountAs(purchases + 1);
            else
                order.CountAs(++purchases);
        }
    }
}
