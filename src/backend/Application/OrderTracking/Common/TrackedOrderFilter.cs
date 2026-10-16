using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Application.OrderTracking.Common;

/// <summary>What the order list is narrowed by — the list's and the Excel's, the same filter.</summary>
public interface ITrackedOrderFilter
{
    /// <summary>The statuses to show; none means every status.</summary>
    TrackedOrderStatus[]? Statuses { get; }

    OrderChannel? Channel { get; }

    OrderKind? Kind { get; }

    /// <summary>Orders with a piece of this kind (Kolye, Yüzük …).</summary>
    int? ProductKindId { get; }

    /// <summary>Orders with a piece in this group (Tasma, Aile …).</summary>
    int? ProductGroupId { get; }

    /// <summary>Orders with a piece picked from stock, or one to be drawn.</summary>
    CatalogFulfilment? Fulfilment { get; }

    /// <summary>Orders with a piece at this production stage.</summary>
    int? StageId { get; }

    /// <summary>Orders with a piece no stage has been given yet.</summary>
    bool? WithoutStage { get; }

    bool? UrgentOnly { get; }

    DateOnly? OrderedFrom { get; }

    DateOnly? OrderedTo { get; }

    /// <summary>
    /// The letters, a name, a phone or a number — matched however it is spaced or punctuated (<see cref="OrderSearchText"/>).
    /// </summary>
    string? SearchTerm { get; }
}

internal static class TrackedOrderFilterExtensions
{
    /// <remarks>
    /// <para><b>The search is a substring match, on purpose</b> — the one exception to "a search box matches a prefix"
    /// besides ikas's own. The shop looks an order up by letters anywhere on a piece: "NKC" must find "N, K, C 6 numara
    /// kalp", and "unut" must find "Unutkan". A prefix cannot. What keeps it cheap is how little it scans: one shop's
    /// orders, the open ones by default, narrowed by the other filters first, from a single pre-folded column
    /// (<see cref="TrackedOrder.SearchKey"/>) — a shop taking 1,500 orders a week has under 80,000 a year.</para>
    /// </remarks>
    public static IQueryable<TrackedOrder> Filter(
        this IQueryable<TrackedOrder> orders,
        ITrackedOrderFilter filter,
        IApplicationDbContext context
    )
    {
        var term = OrderSearchText.Compact(filter.SearchTerm);
        var from = filter.OrderedFrom?.AtShopMidnight();
        var to = filter.OrderedTo?.AddDays(1).AtShopMidnight();
        var catalog = context.OrderCatalogProducts;

        return orders
            .WhereIf(filter.Statuses, o => filter.Statuses!.Contains(o.Status))
            .WhereIf(filter.Channel, o => o.Channel == filter.Channel!.Value)
            .WhereIf(filter.Kind, o => o.Kind == filter.Kind!.Value)
            .WhereIf(
                filter.ProductKindId,
                o =>
                    o.Lines.Any(l =>
                        catalog.Any(p => p.Id == l.CatalogProductId && p.KindId == filter.ProductKindId!.Value)
                    )
            )
            .WhereIf(
                filter.ProductGroupId,
                o =>
                    o.Lines.Any(l =>
                        catalog.Any(p =>
                            p.Id == l.CatalogProductId && p.Groups.Any(g => g.GroupId == filter.ProductGroupId!.Value)
                        )
                    )
            )
            .WhereIf(
                filter.Fulfilment,
                o =>
                    o.Lines.Any(l =>
                        catalog.Any(p => p.Id == l.CatalogProductId && p.Fulfilment == filter.Fulfilment!.Value)
                    )
            )
            .WhereIf(filter.StageId, o => o.Lines.Any(l => l.ProductionStageId == filter.StageId!.Value))
            .WhereIf(filter.WithoutStage == true, o => o.Lines.Any(l => l.ProductionStageId == null))
            .WhereIf(filter.UrgentOnly == true, o => o.IsUrgent)
            .WhereIf(from, o => o.OrderedAt >= from!.Value)
            .WhereIf(to, o => o.OrderedAt < to!.Value)
            .WhereIf(term.Length > 0, o => o.SearchKey.Contains(term));
    }
}
