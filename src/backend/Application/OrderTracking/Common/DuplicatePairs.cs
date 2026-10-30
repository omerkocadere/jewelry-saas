using System.Globalization;
using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Application.OrderTracking.Common;

/// <summary>
/// A repeat customer's counting order with one of its pieces' products, a row per piece: what the duplicate rule reads
/// (<see cref="OrderDuplicates.CandidatesAsync"/>).
/// </summary>
internal sealed record DuplicateCandidate(
    int OrderId,
    int Number,
    TrackedOrderStatus Status,
    DateTimeOffset OrderedAt,
    string CustomerKey,
    string ProductName
);

/// <summary>
/// The duplicate rule over its rows (<see cref="OrderDuplicates"/>): the same customer, a shared product, another
/// order, placed within the window of each other, both ends inclusive.
/// </summary>
/// <remarks>
/// <para><b>Defined here, not by the SQL it replaced.</b> The customer's key compares ordinally, since it is folded
/// before it is stored, and a product's name under tr-TR, blind to case, width and kana. That matches
/// <c>Turkish_CI_AS</c> on Turkish case (<c>İ</c> is the capital of <c>i</c> and <c>I</c> of <c>ı</c>), width and kana.
/// On every host it differs on canonically equivalent sequences (a precomposed and a decomposed ş pair) and, for the
/// key, on fullwidth letters and ß. The rest depends on the host's globalization library: on ICU, expansions (ß/ss,
/// æ/ae) do not pair, where NLS pairs them as the collation did; and a zero-width space (U+200B) splits a name under
/// NLS only, while both ignore a soft hyphen (U+00AD). Trailing spaces count on neither, as SQL Server's <c>=</c> pads
/// the shorter side: a name clipped to its column after a space still matches the name without it.</para>
/// <para><b>Once per product.</b> An order's pieces count once for each product they hold, so two pieces of one product
/// never pair an order with itself, and two products shared with another order name it once.</para>
/// <para><b>Never every pair to find the flagged.</b> One customer's key can hold thousands of orders of one product
/// (the empty key of orders saved before the key existed): <see cref="Flagged"/> looks at each order beside its two
/// neighbours in time, and <see cref="Find(IEnumerable{DuplicateCandidate}, int, IReadOnlySet{int})"/> at a page's
/// orders only.</para>
/// </remarks>
internal static class DuplicatePairs
{
    private static readonly StringComparer ProductNames = CultureInfo
        .GetCultureInfo("tr-TR")
        .CompareInfo.GetStringComparer(
            CompareOptions.IgnoreCase | CompareOptions.IgnoreKanaType | CompareOptions.IgnoreWidth
        );

    /// <summary>For each order of <paramref name="rows"/> that may duplicate another, those others' ids.</summary>
    /// <remarks>An order with none is not in the answer.</remarks>
    public static IReadOnlyDictionary<int, IReadOnlyList<int>> Find(
        IEnumerable<DuplicateCandidate> rows,
        int windowDays
    ) => Others(rows, windowDays, null);

    /// <summary>The same, for the orders of <paramref name="of"/> only: a page's.</summary>
    public static IReadOnlyDictionary<int, IReadOnlyList<int>> Find(
        IEnumerable<DuplicateCandidate> rows,
        int windowDays,
        IReadOnlySet<int> of
    ) => Others(rows, windowDays, of);

    /// <summary>
    /// The orders of <paramref name="rows"/> that may duplicate another: the orders
    /// <see cref="Find(IEnumerable{DuplicateCandidate}, int)"/> answers for.
    /// </summary>
    public static IReadOnlySet<int> Flagged(IEnumerable<DuplicateCandidate> rows, int windowDays)
    {
        var window = TimeSpan.FromDays(windowDays);
        var flagged = new HashSet<int>();
        foreach (var orders in Groups(rows))
        {
            // In time order, the other order nearest to one is beside it.
            for (var i = 1; i < orders.Count; i++)
            {
                if (orders[i].OrderedAt - orders[i - 1].OrderedAt <= window)
                {
                    flagged.Add(orders[i - 1].OrderId);
                    flagged.Add(orders[i].OrderId);
                }
            }
        }
        return flagged;
    }

    private static IReadOnlyDictionary<int, IReadOnlyList<int>> Others(
        IEnumerable<DuplicateCandidate> rows,
        int windowDays,
        IReadOnlySet<int>? of
    )
    {
        var window = TimeSpan.FromDays(windowDays);
        var others = new Dictionary<int, SortedSet<int>>();
        foreach (var orders in Groups(rows))
        {
            for (var i = 0; i < orders.Count; i++)
            {
                var order = orders[i];
                if (of is not null && !of.Contains(order.OrderId))
                    continue;
                // Its others of the product are the ones either side of it within the window.
                for (var j = i - 1; j >= 0 && order.OrderedAt - orders[j].OrderedAt <= window; j--)
                    Add(order.OrderId, orders[j].OrderId);
                for (var j = i + 1; j < orders.Count && orders[j].OrderedAt - order.OrderedAt <= window; j++)
                    Add(order.OrderId, orders[j].OrderId);
            }
        }
        return others.ToDictionary(o => o.Key, IReadOnlyList<int> (o) => [.. o.Value]);

        void Add(int order, int other)
        {
            if (!others.TryGetValue(order, out var found))
                others[order] = found = [];
            found.Add(other);
        }
    }

    /// <summary>Each customer's pieces of one product: the orders that hold one, each once, in time order.</summary>
    private static IEnumerable<List<DuplicateCandidate>> Groups(IEnumerable<DuplicateCandidate> rows) =>
        rows.GroupBy(r => Unpadded(r.CustomerKey), StringComparer.Ordinal)
            .SelectMany(customer => customer.GroupBy(r => Unpadded(r.ProductName), ProductNames))
            .Select(product => product.DistinctBy(r => r.OrderId).OrderBy(r => r.OrderedAt).ToList());

    private static string Unpadded(string text) => text.TrimEnd(' ');
}
