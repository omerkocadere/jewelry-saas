using KuyumSmart.Application.OrderTracking.Common;
using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Tests.OrderTracking;

/// <summary>
/// The duplicate rule over the repeat customers' rows (<see cref="DuplicatePairs"/>): the same customer, a shared
/// product, another order, placed within the window of each other, both ends inclusive. Only what compares alike
/// under ICU and NLS is pinned: Turkish case, case, width and kana, and SQL's padding;
/// <see cref="DuplicateRuleDifferentialTests"/> holds the rule to the SQL it replaced.
/// </summary>
public class DuplicatePairsTests
{
    private const int Window = 10;
    private const string Kolye = "Kazımalı Kolye";
    private const string Ayse = "+905320001122|ayseyilmaz";
    private const string Fatma = "+905330009988|fatmademir";

    private static readonly DateTimeOffset Day0 = new(2026, 10, 1, 9, 30, 0, TimeSpan.FromHours(3));

    /// <summary>One piece of an order: the order's id is its number too.</summary>
    private static DuplicateCandidate Piece(
        int order,
        DateTimeOffset at,
        string product = Kolye,
        string customer = Ayse
    ) => new(order, order, TrackedOrderStatus.Open, at, customer, product);

    /// <summary>Each order with the orders it may duplicate: "1:2 2:1" — "" when none.</summary>
    private static string Pairs(params DuplicateCandidate[] pieces) =>
        string.Join(
            ' ',
            DuplicatePairs
                .Find(pieces, Window)
                .OrderBy(p => p.Key)
                .Select(p => $"{p.Key}:{string.Join(',', p.Value.Order())}")
        );

    [Fact]
    public void Same_customer_same_product_within_window_pairs_both_ways() =>
        Assert.Equal(
            "1:2 2:1",
            Pairs(
                Piece(1, Day0),
                Piece(2, Day0.AddDays(3)),
                // Another product of hers, and someone else's same product, on the days between.
                Piece(3, Day0.AddDays(2), "Harfli Bileklik"),
                Piece(4, Day0.AddDays(1), customer: Fatma)
            )
        );

    /// <summary>Ten days to the tick, read as one instant whatever offset each side was written in.</summary>
    [Fact]
    public void Exact_window_edge_is_inside() =>
        Assert.Equal("1:2 2:1", Pairs(Piece(1, Day0), Piece(2, Day0.AddDays(Window).ToOffset(TimeSpan.Zero))));

    [Fact]
    public void One_day_past_the_window_is_outside() =>
        Assert.Equal(
            "",
            Pairs(
                Piece(1, Day0),
                Piece(2, Day0.AddDays(Window + 1)),
                // A tick past is past too.
                Piece(3, Day0, customer: Fatma),
                Piece(4, Day0.AddDays(Window).AddTicks(1), customer: Fatma)
            )
        );

    [Fact]
    public void Two_pieces_of_one_product_in_one_order_do_not_pair_the_order_with_itself()
    {
        Assert.Equal("", Pairs(Piece(1, Day0), Piece(1, Day0)));
        // Beside another order of the product, each names the other once.
        Assert.Equal("1:2 2:1", Pairs(Piece(1, Day0), Piece(1, Day0), Piece(2, Day0.AddDays(1))));
    }

    [Fact]
    public void Equal_OrderedAt_pairs() => Assert.Equal("1:2 2:1", Pairs(Piece(1, Day0), Piece(2, Day0)));

    private static string Customer(int n) => $"+90532000000{n}|musteri{n}";

    /// <summary>
    /// Turkish case: <c>İ</c> is the capital of <c>i</c> and <c>I</c> of <c>ı</c>, and <c>ı</c> is another letter than
    /// <c>i</c>, so "INCI" is not "ınci" (its last letter) but "INCİ" is. A mark keeps its letter apart.
    /// </summary>
    [Fact]
    public void Product_name_compares_case_insensitively_under_tr_TR() =>
        Assert.Equal(
            "1:2 2:1 5:6 6:5 9:10 10:9",
            Pairs(
                Piece(1, Day0, "İnci Kolye", Customer(1)),
                Piece(2, Day0, "inci kolye", Customer(1)),
                Piece(3, Day0, "ınci kolye", Customer(2)),
                Piece(4, Day0, "inci kolye", Customer(2)),
                Piece(5, Day0, "INCİ KOLYE", Customer(3)),
                Piece(6, Day0, "ınci kolye", Customer(3)),
                Piece(7, Day0, "INCI KOLYE", Customer(4)),
                Piece(8, Day0, "ınci kolye", Customer(4)),
                Piece(9, Day0, Kolye, Customer(5)),
                Piece(10, Day0, "KAZIMALI KOLYE", Customer(5)),
                Piece(11, Day0, "Kolye", Customer(6)),
                Piece(12, Day0, "Kölye", Customer(6))
            )
        );

    /// <summary><c>Turkish_CI_AS</c> is width- and kana-insensitive too: "ＫＯＬＹＥ" is "kolye", "カ" is "か".</summary>
    [Fact]
    public void Product_name_ignores_width_and_kana_as_the_collation_does() =>
        Assert.Equal(
            "1:2 2:1 3:4 4:3",
            Pairs(
                Piece(1, Day0, "ＫＯＬＹＥ", Customer(1)),
                Piece(2, Day0, "kolye", Customer(1)),
                Piece(3, Day0, "カ", Customer(2)),
                Piece(4, Day0, "か", Customer(2))
            )
        );

    /// <summary>
    /// The key is folded before it is stored, so its case is never a second spelling of one customer.
    /// </summary>
    [Fact]
    public void Customer_key_compares_ordinally() =>
        Assert.Equal("", Pairs(Piece(1, Day0), Piece(2, Day0, customer: Ayse.ToUpperInvariant())));

    /// <summary>
    /// SQL Server's <c>=</c> pads the shorter side with spaces, so a name clipped to its column after a space, or a key
    /// an older row was stored with, still matches its trimmed spelling. A leading space is no padding.
    /// </summary>
    [Fact]
    public void Trailing_spaces_are_ignored_the_way_SQL_pads() =>
        Assert.Equal(
            "1:2 2:1 3:4 4:3",
            Pairs(
                Piece(1, Day0, "Kolye"),
                Piece(2, Day0, "Kolye  "),
                Piece(3, Day0, customer: Fatma),
                Piece(4, Day0, customer: Fatma + " "),
                Piece(5, Day0, "Bileklik"),
                Piece(6, Day0, " Bileklik")
            )
        );

    /// <summary>
    /// The flagged orders are the orders <see cref="DuplicatePairs.Find(IEnumerable{DuplicateCandidate}, int)"/> pairs,
    /// over rows drawn at random from a fixed seed: keys and names that differ by case, Turkish letters, trailing
    /// spaces and the empty key, days on and past the window's edges, ties, repeated pieces.
    /// </summary>
    [Fact]
    public void Flagged_is_the_orders_Find_pairs_over_generated_rows()
    {
        var random = new Random(20261030);
        for (var round = 0; round < 500; round++)
        {
            var rows = GeneratedRows(random, random.Next(1, 60));
            foreach (var window in new[] { 0, 1, 3, 10 })
                Assert.Equal(
                    DuplicatePairs.Find(rows, window).Keys.Order(),
                    DuplicatePairs.Flagged(rows, window).Order()
                );
        }
    }

    /// <summary>The list's page asks for its own orders' others: the same answer, narrowed to them.</summary>
    [Fact]
    public void Find_for_some_orders_is_Find_narrowed_to_them()
    {
        var random = new Random(20261031);
        for (var round = 0; round < 500; round++)
        {
            var rows = GeneratedRows(random, random.Next(1, 60));
            var some = rows.Select(r => r.OrderId).Distinct().Where(_ => random.Next(3) == 0).ToHashSet();
            var all = DuplicatePairs.Find(rows, Window);
            Assert.Equal(Shown(all.Where(p => some.Contains(p.Key))), Shown(DuplicatePairs.Find(rows, Window, some)));
        }
    }

    /// <summary>
    /// The empty key of rows saved before the key existed holds every such order of a tenant: thousands of orders of
    /// one product. Flagging them looks at each order's two neighbours in time, never at every other order.
    /// </summary>
    [Fact]
    public void Thousands_of_orders_on_one_key_and_one_product_are_flagged_by_their_neighbours()
    {
        // Two years of them, one every few hours: each has a few dozen others within the window.
        var spread = Enumerable.Range(1, 3_000).Select(i => Piece(i, Day0.AddMinutes(i * 350L), "Kolye", "")).ToList();
        Assert.Equal(DuplicatePairs.Find(spread, Window).Keys.Order(), DuplicatePairs.Flagged(spread, Window).Order());

        // Twenty thousand on one day: every pair would be 400 million; the flagged ones are all of them, and one
        // order's others are the rest.
        var crowded = Enumerable.Range(1, 20_000).Select(i => Piece(i, Day0.AddSeconds(i), "Kolye", "")).ToList();
        Assert.Equal(20_000, DuplicatePairs.Flagged(crowded, Window).Count);
        Assert.Equal(19_999, Assert.Single(DuplicatePairs.Find(crowded, Window, new HashSet<int> { 7 })).Value.Count);
    }

    private static readonly TimeSpan[] GeneratedOffsets =
    [
        TimeSpan.FromHours(3),
        TimeSpan.Zero,
        TimeSpan.FromHours(-5),
    ];
    private static readonly string[] GeneratedKeys = ["", "k1", "k1 ", "k2", "K2", Ayse];
    private static readonly string[] GeneratedProducts =
    [
        "Kolye",
        "kolye",
        "KOLYE ",
        "İnci",
        "inci",
        "ınci",
        "Bileklik",
    ];

    /// <summary>
    /// Orders 1 to <paramref name="orders"/>, each of a drawn customer and day — whole days and edges of the window as
    /// often as odd minutes, each written in a drawn offset, so wall clocks and instants part — with one to three drawn
    /// pieces.
    /// </summary>
    private static List<DuplicateCandidate> GeneratedRows(Random random, int orders)
    {
        var rows = new List<DuplicateCandidate>();
        for (var order = 1; order <= orders; order++)
        {
            var key = GeneratedKeys[random.Next(GeneratedKeys.Length)];
            var at =
                random.Next(2) == 0
                    ? Day0.AddDays(random.Next(0, 25))
                    : Day0.AddMinutes(random.Next(0, 25 * 24 * 60)).AddTicks(random.Next(3) - 1);
            at = at.ToOffset(GeneratedOffsets[random.Next(GeneratedOffsets.Length)]);
            for (var piece = random.Next(1, 4); piece > 0; piece--)
                rows.Add(Piece(order, at, GeneratedProducts[random.Next(GeneratedProducts.Length)], key));
        }
        return rows;
    }

    private static string Shown(IEnumerable<KeyValuePair<int, IReadOnlyList<int>>> found) =>
        string.Join(' ', found.OrderBy(p => p.Key).Select(p => $"{p.Key}:{string.Join(',', p.Value.Order())}"));
}
