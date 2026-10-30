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
/// <para><b>Compared as the database compared them</b> when the rule was SQL, under PROD's <c>Turkish_CI_AS</c> (spec
/// §9.2). The customer's key is folded before it is stored, so it compares ordinally. A product's name compares under
/// tr-TR, blind to case, width and kana as the collation is: <c>İ</c> is the capital of <c>i</c> and <c>I</c> of
/// <c>ı</c>, and a mark keeps its letter apart. Trailing spaces count on neither, because SQL Server's <c>=</c> pads
/// the shorter side: a name clipped to its column after a space still matches the name without it.</para>
/// <para><b>Once per product.</b> An order's pieces count once for each product they hold, so two pieces of one product
/// never pair an order with itself, and two products shared with another order name it once.</para>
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
    )
    {
        var window = TimeSpan.FromDays(windowDays);
        var others = new Dictionary<int, SortedSet<int>>();
        foreach (var customer in rows.GroupBy(r => Unpadded(r.CustomerKey), StringComparer.Ordinal))
        {
            foreach (var product in customer.GroupBy(r => Unpadded(r.ProductName), ProductNames))
            {
                // Each order once, in time order: an order's others of the product are the ones after it within the
                // window, and it is theirs.
                var orders = product.DistinctBy(r => r.OrderId).OrderBy(r => r.OrderedAt).ToList();
                for (var i = 0; i < orders.Count; i++)
                {
                    for (var j = i + 1; j < orders.Count && orders[j].OrderedAt - orders[i].OrderedAt <= window; j++)
                    {
                        Add(orders[i].OrderId, orders[j].OrderId);
                        Add(orders[j].OrderId, orders[i].OrderId);
                    }
                }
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

    private static string Unpadded(string text) => text.TrimEnd(' ');
}
