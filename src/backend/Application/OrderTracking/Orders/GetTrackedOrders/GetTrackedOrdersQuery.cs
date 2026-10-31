using KuyumSmart.Application.OrderTracking.Common;
using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Application.OrderTracking.Orders.GetTrackedOrders;

/// <summary>
/// A page of the tenant's orders, both channels, newest first unless asked otherwise — with "Aranacaklar" on, the
/// soonest call-back first.
/// </summary>
public sealed record GetTrackedOrdersQuery
    : QueryParamsBase,
        IQuery<PaginatedList<TrackedOrderListItemDto>>,
        ITenantScoped,
        ITrackedOrderFilter
{
    /// <summary>What the list may be sorted by — see <see cref="QueryParamsBase.SortableBy"/>.</summary>
    internal static readonly SortColumns Sorts = SortColumns.Of(
        ("number", nameof(TrackedOrder.Number)),
        ("orderedAt", nameof(TrackedOrder.OrderedAt)),
        ("customerName", nameof(TrackedOrder.CustomerName)),
        ("total", nameof(TrackedOrder.Total)),
        ("specialShipDate", nameof(TrackedOrder.SpecialShipDate)),
        ("status", nameof(TrackedOrder.Status)),
        ("created", nameof(TrackedOrder.Created)),
        ("lastActivityAt", nameof(TrackedOrder.LastActivityAt)),
        ("callBackOn", nameof(TrackedOrder.CallBackOn))
    );

    public override SortColumns SortableBy(ICurrentUser caller) => Sorts;

    public TrackedOrderStatus[]? Statuses { get; init; }
    public DateOnly? From { get; init; }
    public DateOnly? To { get; init; }
    public OrderDate? DateOf { get; init; }
    public CallFilter? Call { get; init; }
    public string? CustomerKey { get; init; }
    public OrderPaymentMethod? PaymentMethod { get; init; }
    public OrderPaymentStatus? PaymentStatus { get; init; }
    public string? PaymentNote { get; init; }
    public string? CancelReason { get; init; }
    public OrderChannel? Channel { get; init; }
    public OrderKind? Kind { get; init; }
    public int? ProductKindId { get; init; }
    public int? ProductGroupId { get; init; }
    public CatalogFulfilment? Fulfilment { get; init; }
    public int? ProductId { get; init; }
    public string? ChainType { get; init; }
    public string? Size { get; init; }
    public string? Figure { get; init; }
    public OrderSearchScope? SearchIn { get; init; }
    public int? StageId { get; init; }
    public bool? WithoutStage { get; init; }
    public bool? UpdatedOnly { get; init; }
    public bool? UrgentOnly { get; init; }
    public bool? DuplicatesOnly { get; init; }
    public bool? ConflictsOnly { get; init; }
    public string? City { get; init; }
    public string? District { get; init; }
}

internal sealed class GetTrackedOrdersQueryHandler(IApplicationDbContext context, TimeProvider timeProvider)
    : IQueryHandler<GetTrackedOrdersQuery, PaginatedList<TrackedOrderListItemDto>>
{
    public async Task<Result<PaginatedList<TrackedOrderListItemDto>>> Handle(
        GetTrackedOrdersQuery request,
        CancellationToken cancellationToken
    )
    {
        var window = await OrderDuplicates.WindowAsync(context, cancellationToken);
        var duplicateIds =
            request.DuplicatesOnly == true
                ? await OrderDuplicates.FlaggedIdsAsync(context, window, cancellationToken)
                : null;
        // The page's ids first, then its orders by them (OrdersAsync): the filter runs for the ids, and for the count only
        // when the page cannot tell it. PaginatedList itself, not PageByAsync: an id is no entity to read untracked.
        var ids = await PaginatedList<int>.CreateAsync(
            context
                .TrackedOrders.Filter(request, context, timeProvider.GetTenantToday(), duplicateIds)
                // "Aranacaklar" and "Günü gelmiş" are a call queue: the soonest call-back first, the overdue ones on top.
                // The id the sort adds settles orders of one day, so a page never repeats or skips one. "Aranmışlar" and
                // "Hiç aranmamışlar" have no day to run by, so they stay newest first.
                .OrderBy(
                    request.OrderBy ?? (request.Call.RunsByDay() ? "callBackOn asc" : "orderedAt desc"),
                    GetTrackedOrdersQuery.Sorts
                )
                .Select(o => o.Id),
            request.PageNumberValue,
            request.PageSizeValue,
            cancellationToken
        );
        var orders = await OrdersAsync(ids.Items, cancellationToken);

        var read = await TrackedOrderReadModel.ForAsync(
            context,
            orders,
            timeProvider,
            window,
            latestSteps: true,
            cancellationToken
        );
        var matching = await context.MatchingLinesAsync(request, ids.Items, cancellationToken);
        return new PaginatedList<TrackedOrderListItemDto>(
            [.. orders.Select(order => read.ListItem(order, matching))],
            ids.TotalCount,
            ids.PageNumber,
            ids.PageSize
        );
    }

    /// <summary>The page's orders, in its order, each with its pieces and the pieces' choices.</summary>
    /// <remarks>
    /// <para>By id, so the filter, a search above all, is not run again. Read as one query split in three with the
    /// filter, the page repeated it for its pieces and again for their choices, and a search reads every order of the
    /// tenant (TrackedOrderFilterExtensions.Filter). The ids' own statement reads only what the filter and the order
    /// need, so an order's whole row is read only once it is on the page.</para>
    /// <para>One statement, not three: a page holds 50 orders at most, so the rows its choices repeat are few, and its
    /// orders are not read again for the pieces and again for the choices. An order deleted between the two reads is left
    /// out.</para>
    /// </remarks>
    private async Task<List<TrackedOrder>> OrdersAsync(
        IReadOnlyCollection<int> ids,
        CancellationToken cancellationToken
    )
    {
        if (ids.Count == 0)
            return [];

        var byId = await context
            .TrackedOrders.AsNoTracking()
            .Where(o => ids.Contains(o.Id))
            .Include(o => o.Lines)
            .AsSingleQuery()
            .ToDictionaryAsync(o => o.Id, cancellationToken);
        return [.. ids.Where(byId.ContainsKey).Select(id => byId[id])];
    }
}
