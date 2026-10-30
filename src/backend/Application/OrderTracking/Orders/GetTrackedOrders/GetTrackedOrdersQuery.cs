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
    public DateOnly? ShippedFrom { get; init; }
    public DateOnly? ShippedTo { get; init; }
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
        var page = await context
            .TrackedOrders.Filter(request, context, timeProvider.GetTenantToday(), duplicateIds)
            // "Aranacaklar" and "Günü gelmiş" are a call queue: the soonest call-back first, the overdue ones on top. The id
            // the sort adds settles orders of one day, so a page never repeats or skips one. "Aranmışlar" and "Hiç
            // aranmamışlar" have no day to run by, so they stay newest first.
            .OrderBy(
                request.OrderBy ?? (request.Call.RunsByDay() ? "callBackOn asc" : "orderedAt desc"),
                GetTrackedOrdersQuery.Sorts
            )
            .Include(o => o.Lines)
            .AsSplitQuery()
            .PageByAsync(request, cancellationToken);

        var read = await TrackedOrderReadModel.ForAsync(context, page.Items, timeProvider, window, cancellationToken);
        var matching = await context.MatchingLinesAsync(request, [.. page.Items.Select(o => o.Id)], cancellationToken);
        return page.Map(order => read.ListItem(order, matching));
    }
}
