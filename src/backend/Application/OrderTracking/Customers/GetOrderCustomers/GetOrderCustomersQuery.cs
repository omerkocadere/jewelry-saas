using KuyumSmart.Application.OrderTracking.Common;
using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Application.OrderTracking.Customers.GetOrderCustomers;

/// <summary>A WhatsApp customer on the customers page.</summary>
/// <param name="Key">Who they are — the phone and the folded name — the order list's "one customer" filter.</param>
/// <param name="OrderCount">Their purchases, either channel: every order not cancelled, a resend after a return included, a repair not.</param>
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
/// The tenant's WhatsApp customers, newest activity first — their latest order, else when they were added. The entry
/// form fills a returning customer from it; the "WhatsApp müşterileri" page lists it.
/// <see cref="QueryParamsBase.SearchTerm"/> finds a customer by name or phone, however typed; <see cref="Name"/> with
/// <see cref="Phone"/> finds the one record of that phone and name.
/// </summary>
public sealed record GetOrderCustomersQuery : QueryParamsBase, IQuery<PaginatedList<OrderCustomerDto>>, ITenantScoped
{
    /// <summary>What the page may be sorted by — see <see cref="QueryParamsBase.SortableBy"/>.</summary>
    internal static readonly SortColumns Sorts = SortColumns.Of(
        ("name", nameof(CustomerRow.Name)),
        ("orderCount", nameof(CustomerRow.OrderCount)),
        ("returnCount", nameof(CustomerRow.ReturnCount)),
        // A customer with no order yet is as recent as when they were added.
        ("lastOrderedAt", nameof(CustomerRow.LastActivity))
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
        // "Mükerrerler" narrows by whose orders may be duplicates, read for the whole tenant before the page.
        var flagged = request.DuplicatesOnly == true ? await DuplicateOwnersAsync(null, cancellationToken) : null;

        var customers = context
            .WhatsAppCustomers.WhereIf(
                term.Length > 0,
                c => c.SearchKey.Contains(term) || c.PhoneSearchKey.Contains(term)
            )
            .WhereIf(key, c => c.Key == key)
            .WhereIf(request.City, c => c.City == request.City)
            .WhereIf(request.District, c => c.District == request.District)
            .WhereIf(flagged is not null, c => flagged!.Records.Contains(c.Id) || flagged.WebKeys.Contains(c.Key));
        // The page's ids first, then its rows by them (RowsAsync): the ids' statement works out only the figure the sort
        // runs by, and a figure read customer by customer, the web returns, is read for the page's rows alone.
        var ids = await PaginatedList<int>.CreateAsync(
            CustomerRow
                .Of(context, customers)
                .OrderBy(request.OrderBy ?? "lastOrderedAt desc", GetOrderCustomersQuery.Sorts)
                .Select(c => c.Id),
            request.PageNumberValue,
            request.PageSizeValue,
            cancellationToken
        );
        var page = new PaginatedList<CustomerRow>(
            await RowsAsync(ids.Items, cancellationToken),
            ids.TotalCount,
            ids.PageNumber,
            ids.PageSize
        );
        // Otherwise only the page's own customers are marked — the entry form's name box asks on every keystroke.
        flagged ??= await DuplicateOwnersAsync(page.Items, cancellationToken);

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
            flagged.Records.Contains(c.Id) || flagged.WebKeys.Contains(c.Key)
        ));
    }

    /// <summary>The page's customers, in its order, with their figures. One removed between the two reads is left out.</summary>
    private async Task<List<CustomerRow>> RowsAsync(IReadOnlyCollection<int> ids, CancellationToken cancellationToken)
    {
        if (ids.Count == 0)
            return [];

        var byId = await CustomerRow
            .Of(context, context.WhatsAppCustomers.Where(c => ids.Contains(c.Id)))
            .ToDictionaryAsync(c => c.Id, cancellationToken);
        return [.. ids.Where(byId.ContainsKey).Select(id => byId[id])];
    }

    /// <summary>
    /// Whose orders may be duplicates, as the returns: the record's WhatsApp orders, and web orders of the same phone
    /// and name — of the tenant, or of <paramref name="page"/>'s customers. Read apart from the paged query, so the
    /// page is cut by the owners rather than the rule run once per row.
    /// </summary>
    /// <remarks>
    /// A page reads the rule for the keys of its customers' orders: a record holds its orders by
    /// <see cref="TrackedOrder.CustomerId"/>, and one may be written under another name than the record's, which the
    /// records' own keys would miss.
    /// </remarks>
    private async Task<DuplicateOwners> DuplicateOwnersAsync(
        IReadOnlyCollection<CustomerRow>? page,
        CancellationToken cancellationToken
    )
    {
        if (page is { Count: 0 })
            return new([], []);

        var ids = page?.Select(c => (int?)c.Id).ToList();
        var keys = page?.Select(c => c.Key).ToList();
        var pageOrders = context.TrackedOrders.WhereIf(
            page is not null,
            o => ids!.Contains(o.CustomerId) || (o.Channel == OrderChannel.Web && keys!.Contains(o.CustomerKey))
        );
        // A pair always shares its CustomerKey, so the keys of the page customers' orders hold every pair of theirs.
        var pageKeys = page is null
            ? null
            : await pageOrders.Select(o => o.CustomerKey).Distinct().ToListAsync(cancellationToken);
        var flagged = await OrderDuplicates.FlaggedIdsAsync(
            context,
            await OrderDuplicates.WindowAsync(context, cancellationToken),
            pageKeys,
            cancellationToken
        );
        if (flagged.Count == 0)
            return new([], []);

        var owners = await pageOrders
            .Where(o => flagged.Contains(o.Id))
            .Select(o => new { o.CustomerId, WebKey = o.Channel == OrderChannel.Web ? o.CustomerKey : null })
            .Distinct()
            .ToListAsync(cancellationToken);
        return new(
            [.. owners.Where(o => o.CustomerId is not null).Select(o => o.CustomerId!.Value)],
            owners.Where(o => o.WebKey is not null).Select(o => o.WebKey!).ToHashSet(StringComparer.Ordinal)
        );
    }

    private sealed record DuplicateOwners(HashSet<int> Records, HashSet<string> WebKeys);
}
