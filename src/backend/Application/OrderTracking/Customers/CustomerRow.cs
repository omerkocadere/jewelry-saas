using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Application.OrderTracking.Customers;

/// <summary>
/// A WhatsApp customer with what their orders say — the customers page's row and the drawer's record, counted one way.
/// Set by its members, not a constructor: EF sorts and pages by them.
/// </summary>
internal sealed class CustomerRow
{
    public int Id { get; init; }
    public string Key { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;
    public string Phone { get; init; } = string.Empty;
    public string? City { get; init; }
    public string? District { get; init; }
    public string? AddressLine { get; init; }
    public string? Note { get; init; }

    /// <summary>Their latest order's date; null for a customer added before any order.</summary>
    public DateTimeOffset? LastOrderedAt { get; init; }

    /// <summary>Their latest order's date, else when they were added — the page's "newest activity first".</summary>
    public DateTimeOffset LastActivity { get; init; }

    /// <summary>
    /// Their purchases (<see cref="TrackedOrder.CountsAsPurchase"/>), either channel: the record's WhatsApp orders — new
    /// sales and resends after a return — and web orders of the same phone and name.
    /// </summary>
    public int OrderCount { get; init; }

    /// <summary>Their orders that came back, either channel: the record's WhatsApp orders, and web orders of the same phone and name.</summary>
    public int ReturnCount { get; init; }

    /// <summary>Every WhatsApp order of theirs, any state — a record with one is not deleted.</summary>
    public int AllOrders { get; init; }

    /// <remarks>
    /// The records' orders are read once, grouped by record, with all their figures. A figure written as a subquery of
    /// its own is worked out for every customer before the page is cut, and with no index to answer it SQL Server builds
    /// a worktable for each: 12,465 pages on KuyumSmartTest for 25 rows. The web orders of a customer's phone and name —
    /// their returns, and their purchases — stay a count per customer, sought by its key, which the page reads for its
    /// own rows only (<c>GetOrderCustomersQueryHandler</c>), unless it is sorted by them; a web order held on the record
    /// is one of its orders, not two. The record's own purchases are <see cref="TrackedOrder.CountsAsPurchase"/> written
    /// out in the group: a lambda over a group cannot take the expression.
    /// </remarks>
    public static IQueryable<CustomerRow> Of(IApplicationDbContext context, IQueryable<WhatsAppCustomer> customers) =>
        from c in customers
        join r in context
            .TrackedOrders.Where(o => o.CustomerId != null)
            .GroupBy(o => o.CustomerId)
            .Select(g => new
            {
                CustomerId = g.Key,
                LastOrderedAt = (DateTimeOffset?)g.Max(o => o.OrderedAt),
                OrderCount = (int?)
                    g.Count(o => o.Kind != OrderKind.Repair && o.Status != TrackedOrderStatus.Cancelled),
                Returns = (int?)g.Count(o => o.Status == TrackedOrderStatus.Returned),
                AllOrders = (int?)g.Count(),
            })
            on (int?)c.Id equals r.CustomerId
            into records
        from r in records.DefaultIfEmpty()
        select new CustomerRow
        {
            Id = c.Id,
            Key = c.Key,
            Name = c.Name,
            Phone = c.Phone,
            City = c.City,
            District = c.District,
            AddressLine = c.AddressLine,
            Note = c.Note,
            LastOrderedAt = r.LastOrderedAt,
            LastActivity = r.LastOrderedAt ?? c.Created,
            ReturnCount =
                (r.Returns ?? 0)
                + context.TrackedOrders.Count(o =>
                    o.Status == TrackedOrderStatus.Returned
                    && o.Channel == OrderChannel.Web
                    && o.CustomerKey == c.Key
                    && o.CustomerId != c.Id
                ),
            OrderCount =
                (r.OrderCount ?? 0)
                + context
                    .TrackedOrders.Where(TrackedOrder.CountsAsPurchase)
                    .Count(o => o.Channel == OrderChannel.Web && o.CustomerKey == c.Key && o.CustomerId != c.Id),
            AllOrders = r.AllOrders ?? 0,
        };
}
