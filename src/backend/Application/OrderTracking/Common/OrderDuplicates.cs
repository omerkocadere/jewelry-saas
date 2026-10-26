using System.Linq.Expressions;
using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Application.OrderTracking.Common;

/// <summary>
/// "Mükerrer olabilir": two orders that look like one purchase taken twice — both new sales of the same customer (the
/// phone and the folded name, <see cref="TrackedOrder.CustomerKey"/>), each with a piece of the same product, placed
/// within the owner's window of each other (<see cref="OrderTrackingSettings.DuplicateWindowDays"/>). Either channel,
/// shipped ones too: a second order can come after the first has left.
/// </summary>
/// <remarks>
/// <para><b>Computed when read, never stored.</b> A flag would go stale with every cancel, return, edit and dismissal of
/// either side; the rule is one shop's orders, matched by an indexed <see cref="TrackedOrder.CustomerKey"/>.</para>
/// <para><b>One rule, read three ways</b> (<see cref="Pairs"/>): the list's page asks for its orders' others in one
/// query (<see cref="OfAsync"/>); the "Mükerrerler" filter reads the orders it flags first (<see cref="FlaggedIdsAsync"/>)
/// and the customers page those orders' customers, each in one query of its own, and narrow or mark by what came
/// back.</para>
/// <para><b>Read first, never inside a paged query.</b> Written as an <c>EXISTS</c> under the page's
/// <c>ORDER BY … OFFSET</c>, SQL Server chose a plan that ran the self-join once per row on its way to the first page:
/// 6–17 s on a thousand orders, where the same rule over all of them at once takes milliseconds.</para>
/// <para><b>A product's name is compared as stored</b>, under the database's case-insensitive collation: a piece's name
/// is the catalogue's or ikas's, never typed, so one product reads the same on both orders.</para>
/// </remarks>
internal static class OrderDuplicates
{
    /// <summary>The owner's window, the default when the shop has no settings row yet.</summary>
    public static async Task<int> WindowAsync(IApplicationDbContext context, CancellationToken cancellationToken) =>
        await context
            .OrderTrackingSettings.Select(s => (int?)s.DuplicateWindowDays)
            .FirstOrDefaultAsync(cancellationToken)
        ?? OrderTrackingSettings.DefaultDuplicateWindowDays;

    /// <summary>
    /// An order that takes part: a new sale — a resend or a repair is a deliberate copy of its source — neither cancelled
    /// nor returned (a re-order after a return is no mistake), and not dismissed by the shop.
    /// </summary>
    public static Expression<Func<TrackedOrder, bool>> Counts { get; } =
        o =>
            o.Kind == OrderKind.NewSale
            && o.Status != TrackedOrderStatus.Cancelled
            && o.Status != TrackedOrderStatus.Returned
            && o.DuplicateDismissedAt == null;

    /// <summary>
    /// Every order of the shop that may duplicate another — each once, however many others it has. A handful even in a
    /// busy shop: a duplicate is a mistake, not a habit.
    /// </summary>
    public static async Task<List<int>> FlaggedIdsAsync(
        IApplicationDbContext context,
        int windowDays,
        CancellationToken cancellationToken
    ) =>
        await Pairs(context.TrackedOrders, windowDays)
            .Select(p => p.Order.Id)
            .Distinct()
            .ToListAsync(cancellationToken);

    /// <summary>For each of <paramref name="orders"/>, the other orders it may duplicate, newest first — one query.</summary>
    /// <remarks>An order with none is not in the answer.</remarks>
    public static async Task<IReadOnlyDictionary<int, IReadOnlyList<OrderLinkDto>>> OfAsync(
        IApplicationDbContext context,
        IReadOnlyCollection<TrackedOrder> orders,
        int windowDays,
        CancellationToken cancellationToken
    )
    {
        var ids = orders.Select(o => o.Id).ToList();
        if (ids.Count == 0)
            return new Dictionary<int, IReadOnlyList<OrderLinkDto>>();

        var others = await Pairs(context.TrackedOrders, windowDays)
            .Where(p => ids.Contains(p.Order.Id))
            .Select(p => new
            {
                OrderId = p.Order.Id,
                p.Other.Id,
                p.Other.Number,
                p.Other.Kind,
                p.Other.Status,
                p.Other.OrderedAt,
            })
            .ToListAsync(cancellationToken);

        return others
            .GroupBy(o => o.OrderId)
            .ToDictionary(
                g => g.Key,
                IReadOnlyList<OrderLinkDto> (g) =>
                    [
                        .. g.OrderByDescending(o => o.OrderedAt)
                            .ThenByDescending(o => o.Id)
                            .Select(o => new OrderLinkDto(o.Id, o.Number, o.Kind, o.Status)),
                    ]
            );
    }

    /// <summary>
    /// The rule, written once: every counting order beside each other counting order it may duplicate — both ways, so
    /// each side finds the other.
    /// </summary>
    public static IQueryable<DuplicatePair> Pairs(IQueryable<TrackedOrder> orders, int windowDays)
    {
        var counting = orders.Where(Counts);
        return counting.SelectMany(
            o =>
                counting.Where(x =>
                    x.Id != o.Id
                    && x.CustomerKey == o.CustomerKey
                    && x.OrderedAt >= o.OrderedAt.AddDays(-windowDays)
                    && x.OrderedAt <= o.OrderedAt.AddDays(windowDays)
                    && x.Lines.Any(xl => o.Lines.Any(ol => ol.ProductName == xl.ProductName))
                ),
            (o, x) => new DuplicatePair { Order = o, Other = x }
        );
    }

    /// <summary>An order and another it may duplicate. Set by its members, not a constructor: EF reads through them.</summary>
    internal sealed class DuplicatePair
    {
        public TrackedOrder Order { get; init; } = null!;
        public TrackedOrder Other { get; init; } = null!;
    }
}
