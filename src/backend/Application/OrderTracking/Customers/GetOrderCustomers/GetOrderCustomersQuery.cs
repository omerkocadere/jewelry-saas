using KuyumSmart.Application.OrderTracking.Common;
using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Application.OrderTracking.Customers.GetOrderCustomers;

/// <summary>A WhatsApp customer on the customers page.</summary>
/// <param name="Key">Who they are — the phone and the folded name — the order list's "one customer" filter.</param>
/// <param name="OrderCount">Their WhatsApp purchases: new sales, not cancelled.</param>
/// <param name="ReturnCount">Their orders that came back, either channel.</param>
/// <param name="AllOrders">Every WhatsApp order of theirs, any state — a record with one is not deleted.</param>
/// <param name="LastOrderedAt">Their latest order's date; null for a customer added before any order.</param>
/// <param name="HasDuplicates">An order of theirs — WhatsApp, or web of the same phone and name — may be a duplicate of another ("Mükerrer olabilir").</param>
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
    DateTimeOffset? LastOrderedAt,
    bool HasDuplicates
);

/// <summary>
/// The shop's WhatsApp customers, newest activity first — their latest order, else when they were added. The entry form
/// fills a returning customer from it; the "WhatsApp müşterileri" page lists it. <see cref="QueryParamsBase.SearchTerm"/>
/// finds a customer by name or phone, however typed; <see cref="Name"/> with <see cref="Phone"/> finds the one record of
/// that phone and name.
/// </summary>
public sealed record GetOrderCustomersQuery : QueryParamsBase, IQuery<PaginatedList<OrderCustomerDto>>, ITenantScoped
{
    /// <summary>What the page may be sorted by — see <see cref="QueryParamsBase.SortableBy"/>.</summary>
    internal static readonly SortColumns Sorts = SortColumns.Of(
        ("name", nameof(GetOrderCustomersQueryHandler.CustomerRow.Name)),
        ("orderCount", nameof(GetOrderCustomersQueryHandler.CustomerRow.OrderCount)),
        ("returnCount", nameof(GetOrderCustomersQueryHandler.CustomerRow.ReturnCount)),
        // A customer with no order yet is as recent as when they were added.
        ("lastOrderedAt", nameof(GetOrderCustomersQueryHandler.CustomerRow.LastActivity))
    );

    public override SortColumns SortableBy(ICurrentUser caller) => Sorts;

    public string? Name { get; init; }
    public string? Phone { get; init; }

    /// <summary>The province of the customer's last address.</summary>
    public string? City { get; init; }

    /// <summary>The district of the customer's last address.</summary>
    public string? District { get; init; }

    /// <summary>"Mükerrerler": only the customers with an order that may duplicate another (<see cref="OrderCustomerDto.HasDuplicates"/>).</summary>
    public bool? DuplicatesOnly { get; init; }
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
        // Whose orders may be duplicates, as the returns: the record's WhatsApp orders, and web orders of the same phone
        // and name. Read once for the shop, before the page — asked per customer inside the paged query, SQL Server ran the
        // rule once per row (OrderDuplicates' remarks) — and both narrow "Mükerrerler" and mark the page's rows.
        var owners = await OrderDuplicates
            .Pairs(context.TrackedOrders, await OrderDuplicates.WindowAsync(context, cancellationToken))
            .Select(p => new
            {
                p.Order.CustomerId,
                WebKey = p.Order.Channel == OrderChannel.Web ? p.Order.CustomerKey : null,
            })
            .Distinct()
            .ToListAsync(cancellationToken);
        var records = owners.Where(o => o.CustomerId is not null).Select(o => o.CustomerId!.Value).ToHashSet();
        var webKeys = owners.Where(o => o.WebKey is not null).Select(o => o.WebKey!).ToHashSet(StringComparer.Ordinal);

        var customers = context
            .WhatsAppCustomers.WhereIf(
                term.Length > 0,
                c => c.SearchKey.Contains(term) || c.PhoneSearchKey.Contains(term)
            )
            .WhereIf(key, c => c.Key == key)
            .WhereIf(request.City, c => c.City == request.City)
            .WhereIf(request.District, c => c.District == request.District)
            .WhereIf(request.DuplicatesOnly == true, c => records.Contains(c.Id) || webKeys.Contains(c.Key))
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
                LastActivity =
                    context.TrackedOrders.Where(o => o.CustomerId == c.Id).Max(o => (DateTimeOffset?)o.OrderedAt)
                    ?? c.Created,
                // Returns of either channel: the record's WhatsApp orders, and web orders of the same phone and name.
                ReturnCount = context.TrackedOrders.Count(o =>
                    o.Status == TrackedOrderStatus.Returned
                    && (o.CustomerId == c.Id || (o.Channel == OrderChannel.Web && o.CustomerKey == c.Key))
                ),
                OrderCount = context.TrackedOrders.Count(o =>
                    o.CustomerId == c.Id && o.Kind == OrderKind.NewSale && o.Status != TrackedOrderStatus.Cancelled
                ),
                AllOrders = context.TrackedOrders.Count(o => o.CustomerId == c.Id),
            })
            .OrderBy(request.OrderBy ?? "lastOrderedAt desc", GetOrderCustomersQuery.Sorts);
        var page = await customers.PageByAsync(request, cancellationToken);

        return page.Map(c => new OrderCustomerDto(
            c.Id,
            c.Key,
            c.Name,
            c.Phone,
            c.City,
            c.District,
            c.AddressLine,
            c.OrderCount,
            c.ReturnCount,
            c.AllOrders,
            c.LastOrderedAt,
            records.Contains(c.Id) || webKeys.Contains(c.Key)
        ));
    }

    /// <summary>A customer with what their orders say. Set by its members, not a constructor: EF sorts and pages by them.</summary>
    internal sealed class CustomerRow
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
        public DateTimeOffset LastActivity { get; init; }
        public int OrderCount { get; init; }
        public int ReturnCount { get; init; }
        public int AllOrders { get; init; }
    }
}
