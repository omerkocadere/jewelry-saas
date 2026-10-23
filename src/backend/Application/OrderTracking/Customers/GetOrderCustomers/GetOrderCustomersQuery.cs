using KuyumSmart.Application.OrderTracking.Places;
using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Application.OrderTracking.Customers.GetOrderCustomers;

/// <summary>A WhatsApp customer, as their latest order has them.</summary>
/// <param name="Key">Who they are — the phone and the folded name (<see cref="TrackedOrder.CustomerKey"/>).</param>
/// <param name="OrderCount">Their WhatsApp purchases: new sales, not cancelled.</param>
/// <param name="ReturnCount">Their orders that came back, either channel.</param>
public sealed record OrderCustomerDto(
    string Key,
    string Name,
    string Phone,
    string City,
    string District,
    string AddressLine,
    int OrderCount,
    int ReturnCount,
    DateTimeOffset LastOrderedAt
);

/// <summary>
/// The shop's WhatsApp customers, read from their orders — one row per customer, with the name, phone and address of
/// their latest order, newest first. The entry form fills a returning customer from it; the "WhatsApp müşterileri" page
/// lists it. <see cref="QueryParamsBase.SearchTerm"/> finds a customer by name or phone, however typed; a name and a
/// phone together ask for that one customer.
/// </summary>
public sealed record GetOrderCustomersQuery : QueryParamsBase, IQuery<PaginatedList<OrderCustomerDto>>, ITenantScoped
{
    /// <summary>With <see cref="Phone"/>: the one customer this name and phone are.</summary>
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
                : TrackedOrder.KeyOf(request.Name, AddressParser.NormalizePhone(request.Phone) ?? request.Phone.Trim());

        var orders = context
            .TrackedOrders.Where(o => o.Channel == OrderChannel.WhatsApp && o.CustomerKey != "")
            .WhereIf(key, o => o.CustomerKey == key)
            .WhereIf(term.Length > 0, o => o.CustomerSearchKey.Contains(term) || o.PhoneSearchKey.Contains(term));
        var customers = orders
            .GroupBy(o => o.CustomerKey)
            .Select(g => new CustomerRow
            {
                Key = g.Key,
                LastId = g.Max(o => o.Id),
                LastOrderedAt = g.Max(o => o.OrderedAt),
                OrderCount = g.Count(o => o.Kind == OrderKind.NewSale && o.Status != TrackedOrderStatus.Cancelled),
            })
            .OrderByDescending(c => c.LastOrderedAt)
            .ThenBy(c => c.Key);
        var page = await customers.PageByAsync(
            request,
            orders.Select(o => o.CustomerKey).Distinct(),
            cancellationToken
        );

        var keys = page.Items.Select(c => c.Key).ToList();
        var lastIds = page.Items.Select(c => c.LastId).ToList();
        var latest = await context
            .TrackedOrders.Where(o => lastIds.Contains(o.Id))
            .Select(o => new
            {
                o.Id,
                o.CustomerName,
                o.Phone,
                o.City,
                o.District,
                o.AddressLine,
            })
            .ToDictionaryAsync(o => o.Id, cancellationToken);
        var returns = await context
            .TrackedOrders.Where(o => keys.Contains(o.CustomerKey) && o.Status == TrackedOrderStatus.Returned)
            .GroupBy(o => o.CustomerKey)
            .Select(g => new { g.Key, Count = g.Count() })
            .ToDictionaryAsync(r => r.Key, r => r.Count, cancellationToken);

        return page.Map(c =>
        {
            var last = latest[c.LastId];
            return new OrderCustomerDto(
                c.Key,
                last.CustomerName,
                last.Phone,
                last.City,
                last.District,
                last.AddressLine,
                c.OrderCount,
                returns.GetValueOrDefault(c.Key),
                c.LastOrderedAt
            );
        });
    }

    /// <summary>A customer's group of orders. Set by its members, not a constructor: EF sorts and pages by them.</summary>
    private sealed class CustomerRow
    {
        public string Key { get; init; } = string.Empty;
        public int LastId { get; init; }
        public DateTimeOffset LastOrderedAt { get; init; }
        public int OrderCount { get; init; }
    }
}
