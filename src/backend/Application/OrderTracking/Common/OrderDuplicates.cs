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
/// small share of the tenant's orders — and <see cref="DuplicatePairs"/> pairs them; how it compares two keys or names
/// is defined there, not by the SQL it replaced. It is read three ways: the "Mükerrerler" filter, its count and the
/// export take the orders it flags (<see cref="FlaggedIdsAsync(IApplicationDbContext, int, CancellationToken)"/>); the
/// list's page its orders' others, for the page's customers only (<see cref="OfAsync"/>); and the customers page its
/// customers' flagged orders' owners.</para>
/// <para><b>Bounded whichever tenant compiled the plan.</b> SQL Server keeps the plan compiled for a query's first
/// caller. Written in SQL, the rule matched a tenant's orders against each other, and a small tenant's plan ran that
/// match once per order of a big one: past 90 s on PROD (#261). Even one statement with the repeat customers in a
/// subquery followed whichever tenant compiled it, so <see cref="CandidatesAsync"/> is two, and a tenant reads within
/// twice its own plan's pages under another tenant's (<c>DuplicatePlanStabilityTests</c>).</para>
/// </remarks>
public static class OrderDuplicates
{
    /// <summary>
    /// The most repeat customers one rows statement asks for: under SQL Server's 2,100 parameters, the tenant's beside
    /// them, past which EF would send the keys as one JSON array instead.
    /// </summary>
    private const int KeysPerStatement = 2_000;

    /// <summary>The owner's window, the default when the tenant has no settings row yet.</summary>
    internal static async Task<int> WindowAsync(IApplicationDbContext context, CancellationToken cancellationToken) =>
        await context
            .OrderTrackingSettings.Select(s => (int?)s.DuplicateWindowDays)
            .FirstOrDefaultAsync(cancellationToken)
        ?? OrderTrackingSettings.DefaultDuplicateWindowDays;

    /// <summary>
    /// An order that takes part: a new sale — a resend or a repair is a deliberate copy of its source — neither cancelled
    /// nor returned (a re-order after a return is no mistake), and not dismissed by the tenant.
    /// </summary>
    /// <remarks>
    /// The one part of the rule outside this assembly: the save asks it of an order before and after a change, so the
    /// open pages count the duplicates again only when an order joined or left them (<c>OrderChangeInterceptor</c>). It
    /// reads the order's own columns only, which is all the save has of the order as it was.
    /// </remarks>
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
    /// rows, by those keys. The keys reach SQL Server as one parameter each, padded, so the second statement's plan is
    /// compiled for about that many customers and shared only by tenants with about as many. They go in batches
    /// (<see cref="KeysPerStatement"/>), so EF never trades them for one JSON array, which SQL Server guesses at 50
    /// rows and reads by nested loops. As one statement, with the keys in a subquery, a small tenant's plan was the big
    /// tenant's too.
    /// </remarks>
    internal static async Task<List<DuplicateCandidate>> CandidatesAsync(
        IApplicationDbContext context,
        IReadOnlyCollection<string>? customerKeys,
        CancellationToken cancellationToken
    )
    {
        if (customerKeys is { Count: 0 })
            return [];

        var counting = context.TrackedOrders.Where(Counts);
        var repeatCustomers = await counting
            .WhereIf(customerKeys is not null, o => customerKeys!.Contains(o.CustomerKey))
            .GroupBy(o => o.CustomerKey)
            .Where(g => g.Count() > 1)
            .Select(g => g.Key)
            .ToListAsync(cancellationToken);

        var rows = new List<DuplicateCandidate>();
        foreach (var batch in repeatCustomers.Chunk(KeysPerStatement))
        {
            rows.AddRange(
                await counting
                    .Where(o => batch.Contains(o.CustomerKey))
                    .SelectMany(
                        o => o.Lines,
                        (o, l) =>
                            new DuplicateCandidate(o.Id, o.Number, o.Status, o.OrderedAt, o.CustomerKey, l.ProductName)
                    )
                    .ToListAsync(cancellationToken)
            );
        }
        return rows;
    }

    /// <summary>
    /// Every order of the tenant that may duplicate another — each once, however many others it has. A handful even in
    /// a busy tenant: a duplicate is a mistake, not a habit.
    /// </summary>
    internal static Task<List<int>> FlaggedIdsAsync(
        IApplicationDbContext context,
        int windowDays,
        CancellationToken cancellationToken
    ) => FlaggedIdsAsync(context, windowDays, null, cancellationToken);

    /// <summary>The same, of <paramref name="customerKeys"/>' customers only, when given.</summary>
    internal static async Task<List<int>> FlaggedIdsAsync(
        IApplicationDbContext context,
        int windowDays,
        IReadOnlyCollection<string>? customerKeys,
        CancellationToken cancellationToken
    ) => [.. DuplicatePairs.Flagged(await CandidatesAsync(context, customerKeys, cancellationToken), windowDays)];

    /// <summary>
    /// For each of <paramref name="orders"/>, the other orders it may duplicate, newest first: the rule read for their
    /// customers only.
    /// </summary>
    /// <remarks>An order with none is not in the answer.</remarks>
    internal static async Task<IReadOnlyDictionary<int, IReadOnlyList<DuplicateOrderDto>>> OfAsync(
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
        var pairs = DuplicatePairs.Find(rows, windowDays, orders.Select(o => o.Id).ToHashSet());
        var others = rows.DistinctBy(r => r.OrderId)
            .ToDictionary(r => r.OrderId, r => new DuplicateOrderDto(r.OrderId, r.Number, r.Status, r.OrderedAt));
        return pairs.ToDictionary(
            p => p.Key,
            IReadOnlyList<DuplicateOrderDto> (p) =>
                [
                    .. p
                        .Value.Select(other => others[other])
                        .OrderByDescending(d => d.OrderedAt)
                        .ThenByDescending(d => d.Id),
                ]
        );
    }
}
