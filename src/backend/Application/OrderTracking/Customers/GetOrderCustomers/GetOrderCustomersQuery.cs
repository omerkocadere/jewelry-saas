using KuyumSmart.Application.OrderTracking.Common;
using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Application.OrderTracking.Customers.GetOrderCustomers;

/// <summary>A WhatsApp customer on the customers page.</summary>
/// <param name="Key">Who they are — the phone and the folded name — the order list's "one customer" filter.</param>
/// <param name="OrderCount">Their WhatsApp purchases: new sales, not cancelled.</param>
/// <param name="ReturnCount">Their orders that came back, either channel.</param>
/// <param name="AllOrders">Every WhatsApp order of theirs, any state — a record with one is not deleted.</param>
/// <param name="LastOrderedAt">Their latest order's date; null for a customer added before any order.</param>
public sealed record OrderCustomerDto(
    int Id,
    string Key,
    string Name,
    string Phone,
    string? City,
    string? District,
    string? AddressLine,
    int OrderCount,
    int ReturnCount,
    int AllOrders,
    DateTimeOffset? LastOrderedAt
);

/// <summary>
/// The shop's WhatsApp customers, newest activity first — their latest order, else when they were added. The entry form
/// fills a returning customer from it; the "WhatsApp müşterileri" page lists it. <see cref="QueryParamsBase.SearchTerm"/>
/// finds a customer by name or phone, however typed; <see cref="Name"/> with <see cref="Phone"/> finds the one record of
/// that phone and name.
/// </summary>
public sealed record GetOrderCustomersQuery : QueryParamsBase, IQuery<PaginatedList<OrderCustomerDto>>, ITenantScoped
{
    public string? Name { get; init; }
    public string? Phone { get; init; }
}

internal sealed class GetOrderCustomersQueryHandler(IApplicationDbContext context)
    : IQueryHandler<GetOrderCustomersQuery, PaginatedList<OrderCustomerDto>>
{
    public async Task<Result<PaginatedList<OrderCustomerDto>>> Handle(
        GetOrderCustomersQuery request,
        CancellationToken cancellationToken
    )
    {
        var term = OrderSearchText.Compact(request.SearchTerm);
        var key =
            string.IsNullOrWhiteSpace(request.Name) || string.IsNullOrWhiteSpace(request.Phone)
                ? null
                : TrackedOrderFormRules.CustomerKeyOf(request.Name, request.Phone);
        var customers = context
            .WhatsAppCustomers.WhereIf(
                term.Length > 0,
                c => c.SearchKey.Contains(term) || c.PhoneSearchKey.Contains(term)
            )
            .WhereIf(key, c => c.Key == key)
            .Select(c => new CustomerRow
            {
                Id = c.Id,
                Key = c.Key,
                Name = c.Name,
                Phone = c.Phone,
                City = c.City,
                District = c.District,
                AddressLine = c.AddressLine,
                LastOrderedAt = context
                    .TrackedOrders.Where(o => o.CustomerId == c.Id)
                    .Max(o => (DateTimeOffset?)o.OrderedAt),
                Created = c.Created,
                OrderCount = context.TrackedOrders.Count(o =>
                    o.CustomerId == c.Id && o.Kind == OrderKind.NewSale && o.Status != TrackedOrderStatus.Cancelled
                ),
                AllOrders = context.TrackedOrders.Count(o => o.CustomerId == c.Id),
            })
            .OrderByDescending(c => c.LastOrderedAt ?? c.Created)
            .ThenByDescending(c => c.Id);
        var page = await customers.PageByAsync(request, cancellationToken);

        // Returns of either channel: the record's WhatsApp orders, and web orders of the same phone and name.
        var ids = page.Items.Select(c => c.Id).ToList();
        var keys = page.Items.Select(c => c.Key).ToList();
        var whatsApp = await context
            .TrackedOrders.Where(o =>
                o.CustomerId != null && ids.Contains(o.CustomerId.Value) && o.Status == TrackedOrderStatus.Returned
            )
            .GroupBy(o => o.CustomerId!.Value)
            .Select(g => new { g.Key, Count = g.Count() })
            .ToDictionaryAsync(r => r.Key, r => r.Count, cancellationToken);
        var web = await context
            .TrackedOrders.Where(o =>
                o.Channel == OrderChannel.Web && keys.Contains(o.CustomerKey) && o.Status == TrackedOrderStatus.Returned
            )
            .GroupBy(o => o.CustomerKey)
            .Select(g => new { g.Key, Count = g.Count() })
            .ToDictionaryAsync(r => r.Key, r => r.Count, cancellationToken);

        return page.Map(c => new OrderCustomerDto(
            c.Id,
            c.Key,
            c.Name,
            c.Phone,
            c.City,
            c.District,
            c.AddressLine,
            c.OrderCount,
            whatsApp.GetValueOrDefault(c.Id) + web.GetValueOrDefault(c.Key),
            c.AllOrders,
            c.LastOrderedAt
        ));
    }

    /// <summary>A customer with what their orders say. Set by its members, not a constructor: EF sorts and pages by them.</summary>
    private sealed class CustomerRow
    {
        public int Id { get; init; }
        public string Key { get; init; } = string.Empty;
        public string Name { get; init; } = string.Empty;
        public string Phone { get; init; } = string.Empty;
        public string? City { get; init; }
        public string? District { get; init; }
        public string? AddressLine { get; init; }
        public DateTimeOffset? LastOrderedAt { get; init; }
        public DateTimeOffset Created { get; init; }
        public int OrderCount { get; init; }
        public int AllOrders { get; init; }
    }
}
