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

    /// <summary>Their WhatsApp purchases: new sales, not cancelled.</summary>
    public int OrderCount { get; init; }

    /// <summary>Their orders that came back, either channel: the record's WhatsApp orders, and web orders of the same phone and name.</summary>
    public int ReturnCount { get; init; }

    /// <summary>Every WhatsApp order of theirs, any state — a record with one is not deleted.</summary>
    public int AllOrders { get; init; }

    public static IQueryable<CustomerRow> Of(IApplicationDbContext context, IQueryable<WhatsAppCustomer> customers) =>
        customers
            .Select(c => new
            {
                Customer = c,
                LastOrderedAt = context
                    .TrackedOrders.Where(o => o.CustomerId == c.Id)
                    .Max(o => (DateTimeOffset?)o.OrderedAt),
            })
            .Select(x => new CustomerRow
            {
                Id = x.Customer.Id,
                Key = x.Customer.Key,
                Name = x.Customer.Name,
                Phone = x.Customer.Phone,
                City = x.Customer.City,
                District = x.Customer.District,
                AddressLine = x.Customer.AddressLine,
                Note = x.Customer.Note,
                LastOrderedAt = x.LastOrderedAt,
                LastActivity = x.LastOrderedAt ?? x.Customer.Created,
                ReturnCount = context.TrackedOrders.Count(o =>
                    o.Status == TrackedOrderStatus.Returned
                    && (
                        o.CustomerId == x.Customer.Id
                        || (o.Channel == OrderChannel.Web && o.CustomerKey == x.Customer.Key)
                    )
                ),
                OrderCount = context.TrackedOrders.Count(o =>
                    o.CustomerId == x.Customer.Id
                    && o.Kind == OrderKind.NewSale
                    && o.Status != TrackedOrderStatus.Cancelled
                ),
                AllOrders = context.TrackedOrders.Count(o => o.CustomerId == x.Customer.Id),
            });
}
