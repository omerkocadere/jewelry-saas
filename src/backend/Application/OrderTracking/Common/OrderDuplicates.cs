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
/// <para><b>Computed when read, never stored.</b> A flag would go stale with every cancel, return, edit and dismissal
/// of either side.</para>
/// <para><b>The rule is C#, its data the repeat customers' rows.</b> <see cref="CandidatesAsync"/> reads the tenant's
/// counting orders of customers with two or more of them, with their pieces' products — most customers order once, so a
/// busy tenant's few hundred rows — and <see cref="DuplicatePairs"/> pairs them, comparing as the database's collation
/// did when the rule was SQL. It is read three ways: the "Mükerrerler" filter, its count and the export take the orders
/// it flags (<see cref="FlaggedIdsAsync"/>); the list's page its orders' others, for the page's customers only
/// (<see cref="OfAsync"/>); and the customers page the flagged orders' owners.</para>
/// <para><b>Bounded whichever tenant compiled the plan.</b> SQL Server keeps the plan compiled for a query's first
/// caller. Written in SQL, the rule matched a tenant's orders against each other, and a small tenant's plan ran that
/// match once per order of a big one: past 90 s on PROD (#261). Even one statement with the repeat customers in a
/// subquery followed whichever tenant compiled it, so <see cref="CandidatesAsync"/> is two, and reads the same pages
/// for a tenant under any tenant's plans (<c>DuplicatePlanStabilityTests</c>).</para>
/// <para><b>Trap, kept on purpose:</b> a soft hyphen (U+00AD) or zero-width space (U+200B) does not split a product
/// name here, though <c>Turkish_CI_AS</c> kept them apart; the names are the catalogue's or ikas's, and an ordinal
/// compare would lose Turkish case with them (<c>DuplicatePairsTests</c>).</para>
/// </remarks>
internal static class OrderDuplicates
{
    /// <summary>The owner's window, the default when the tenant has no settings row yet.</summary>
    public static async Task<int> WindowAsync(IApplicationDbContext context, CancellationToken cancellationToken) =>
        await context
            .OrderTrackingSettings.Select(s => (int?)s.DuplicateWindowDays)
            .FirstOrDefaultAsync(cancellationToken)
        ?? OrderTrackingSettings.DefaultDuplicateWindowDays;

    /// <summary>
    /// An order that takes part: a new sale — a resend or a repair is a deliberate copy of its source — neither cancelled
    /// nor returned (a re-order after a return is no mistake), and not dismissed by the tenant.
    /// </summary>
    public static Expression<Func<TrackedOrder, bool>> Counts { get; } =
        o =>
            o.Kind == OrderKind.NewSale
            && o.Status != TrackedOrderStatus.Cancelled
            && o.Status != TrackedOrderStatus.Returned
            && o.DuplicateDismissedAt == null;

    /// <summary>
    /// The rule's rows: the tenant's counting orders whose customer holds two or more of them, a row per piece — of
    /// <paramref name="customerKeys"/>' customers only, when given. A customer's orders pair only with each other, so a
    /// page's customers are all its orders need.
    /// </summary>
    /// <remarks>
    /// Two statements: the repeat customers' keys, one pass over the tenant's keys whatever the plan, and then their
    /// rows, by those keys. The keys reach SQL Server as one parameter each, so the second statement's plan is compiled
    /// for that many customers and shared only by tenants with about as many. Past SQL Server's 2,100 parameters EF
    /// sends them as one JSON array, which SQL Server guesses at 50 rows: every such tenant reads by nested loops, a
    /// few seeks per repeat customer. Asked as one statement, with the keys in a subquery, a 9-order tenant's plan read
    /// a 5,000-order tenant's repeat customers one seek at a time, 3.6 times the reads of the plan compiled for the big
    /// tenant itself, and the gap grows with the tenant (4.5 times at 20,000).
    /// </remarks>
    public static async Task<List<DuplicateCandidate>> CandidatesAsync(
        IApplicationDbContext context,
        IReadOnlyCollection<string>? customerKeys,
        CancellationToken cancellationToken
    )
    {
        var counting = context.TrackedOrders.Where(Counts);
        var repeatCustomers = await counting
            .WhereIf(customerKeys is not null, o => customerKeys!.Contains(o.CustomerKey))
            .GroupBy(o => o.CustomerKey)
            .Where(g => g.Count() > 1)
            .Select(g => g.Key)
            .ToListAsync(cancellationToken);
        if (repeatCustomers.Count == 0)
            return [];

        return await counting
            .Where(o => repeatCustomers.Contains(o.CustomerKey))
            .SelectMany(
                o => o.Lines,
                (o, l) => new DuplicateCandidate(o.Id, o.Number, o.Status, o.OrderedAt, o.CustomerKey, l.ProductName)
            )
            .ToListAsync(cancellationToken);
    }

    /// <summary>
    /// Every order of the tenant that may duplicate another — each once, however many others it has. A handful even in
    /// a busy tenant: a duplicate is a mistake, not a habit.
    /// </summary>
    public static async Task<List<int>> FlaggedIdsAsync(
        IApplicationDbContext context,
        int windowDays,
        CancellationToken cancellationToken
    ) => [.. DuplicatePairs.Find(await CandidatesAsync(context, null, cancellationToken), windowDays).Keys];

    /// <summary>For each of <paramref name="orders"/>, the other orders it may duplicate, newest first — one query.</summary>
    /// <remarks>An order with none is not in the answer.</remarks>
    public static async Task<IReadOnlyDictionary<int, IReadOnlyList<DuplicateOrderDto>>> OfAsync(
        IApplicationDbContext context,
        IReadOnlyCollection<TrackedOrder> orders,
        int windowDays,
        CancellationToken cancellationToken
    )
    {
        if (orders.Count == 0)
            return new Dictionary<int, IReadOnlyList<DuplicateOrderDto>>();

        var rows = await CandidatesAsync(
            context,
            [.. orders.Select(o => o.CustomerKey).Distinct(StringComparer.Ordinal)],
            cancellationToken
        );
        var pairs = DuplicatePairs.Find(rows, windowDays);
        var others = rows.DistinctBy(r => r.OrderId)
            .ToDictionary(r => r.OrderId, r => new DuplicateOrderDto(r.OrderId, r.Number, r.Status, r.OrderedAt));
        return orders
            .Select(o => o.Id)
            .Distinct()
            .Where(pairs.ContainsKey)
            .ToDictionary(
                id => id,
                IReadOnlyList<DuplicateOrderDto> (id) =>
                    [
                        .. pairs[id]
                            .Select(other => others[other])
                            .OrderByDescending(d => d.OrderedAt)
                            .ThenByDescending(d => d.Id),
                    ]
            );
    }
}
