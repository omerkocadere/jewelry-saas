using System.Globalization;
using KuyumSmart.Application.OrderTracking.Common;
using KuyumSmart.Application.OrderTracking.Customers.GetOrderCustomers;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.OrderTracking;
using KuyumSmart.Infrastructure.Data;
using KuyumSmart.Tests.TestSupport;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace KuyumSmart.Tests.OrderTracking;

/// <summary>
/// The duplicate rule in C# (<see cref="DuplicatePairs"/> over <see cref="OrderDuplicates.CandidatesAsync"/>) against
/// the SQL it replaced, kept here as the oracle (<see cref="OldPairs"/>): over the same two seeded tenants, on a
/// database of PROD's collation, every reader answers what the old SQL answered (spec §9.2).
/// </summary>
/// <remarks>
/// Tenant A holds every case once: the window's edges, a tie, two pieces of one product, every order that never takes
/// part, Turkish case, width, and the padding SQL's <c>=</c> applies to a clipped name and to a key an older row was
/// stored with. Tenant B holds A's customers under a three-day window, so a rule that read across tenants, or with A's
/// window, would answer otherwise.
/// </remarks>
[Collection(SqlServerCollection.Name)]
public class DuplicateRuleDifferentialTests(SqlServerFixture fixture) : IAsyncLifetime
{
    /// <summary>The tenants this test seeded, whose rows go when it ends.</summary>
    private readonly List<int> _tenants = [];

    private FakeCurrentUser Seeded(FakeCurrentUser tenant)
    {
        _tenants.Add(tenant.TenantId!.Value);
        return tenant;
    }

    public Task InitializeAsync() => Task.CompletedTask;

    /// <summary>
    /// Removes the seeded tenants' rows from the fixture's database, which every other SQL test shares, and checks that
    /// no table of the model still holds one.
    /// </summary>
    /// <remarks>
    /// An order's lines, their choices, its calls and its events go with it, and a resend or repair goes in the same
    /// statement as the order it copies; the customer records go after the orders that name them.
    /// </remarks>
    public async Task DisposeAsync()
    {
        if (_tenants.Count == 0)
            return;

        var tenants = string.Join(", ", _tenants.Select((_, i) => $"@t{i}"));
        // The orders go first: they hold the reasons cancelled ones were cancelled with, and the table refuses their delete.
        string[] seeded =
        [
            "TrackedOrders",
            "OrderCancelReasons",
            "WhatsAppCustomers",
            "OrderTrackingSettings",
            "TrackedOrderCounters",
        ];
        List<string> owned;
        await using (var db = fixture.CreateContext())
            owned =
            [
                .. db
                    .Model.GetEntityTypes()
                    .Where(t =>
                        t.GetTableName() is not null && t.FindProperty(nameof(ITenantEntity.TenantId)) is not null
                    )
                    .Select(t => $"[{t.GetSchema() ?? "dbo"}].[{t.GetTableName()}]")
                    .Distinct(),
            ];

        await using var connection = new SqlConnection(fixture.ConnectionString);
        await connection.OpenAsync();

        await using (
            var remove = Command(seeded.Select(table => $"DELETE FROM [{table}] WHERE [TenantId] IN ({tenants});"))
        )
            await remove.ExecuteNonQueryAsync();

        var left = new List<string>();
        await using (
            var holding = Command([
                string.Join(
                    " UNION ALL ",
                    owned.Select(table =>
                        $"SELECT N'{table}' WHERE EXISTS (SELECT 1 FROM {table} WHERE [TenantId] IN ({tenants}))"
                    )
                ),
            ])
        )
        await using (var reader = await holding.ExecuteReaderAsync())
            while (await reader.ReadAsync())
                left.Add(reader.GetString(0));
        Assert.Empty(left);

        SqlCommand Command(IEnumerable<string> statements)
        {
            var command = new SqlCommand(string.Join(Environment.NewLine, statements), connection);
            command.Parameters.AddRange([.. _tenants.Select((tenant, i) => new SqlParameter($"@t{i}", tenant))]);
            return command;
        }
    }

    private static readonly DateTimeOffset Start = new(2026, 9, 1, 9, 0, 0, TimeSpan.Zero);
    private const string Kolye = "Kazımalı Kolye";
    private const string Bileklik = "Harfli Bileklik";

    /// <summary>A name one short of its column.</summary>
    private static readonly string Unclipped = new('x', TrackedOrderLine.NameMaxLength - 1);

    /// <summary>The same name and a word more, past its column: cut after the space, so stored ending in one.</summary>
    private static readonly string Clipped = Unclipped + " uzun";

    private static readonly OrderCustomer Ayse = Customer("Ayşe Yılmaz", 1);
    private static readonly OrderCustomer Fatma = Customer("Fatma Demir", 2);
    private static readonly OrderCustomer Hulya = Customer("Hande Şen", 3);
    private static readonly OrderCustomer Zeynep = Customer("Zeynep Kaya", 4);
    private static readonly OrderCustomer Rana = Customer("Rabia Kılınç", 19);

    private static DateTimeOffset Day(int day) => Start.AddDays(day);

    private static OrderCustomer Customer(string name, int phone) =>
        new(name, $"+90532{phone:D7}", "İstanbul", "Avcılar", "Merkez mah.");

    private static OrderLineDraft Piece(string product) =>
        new(null, null, product, null, 1, 1000m, new LineAttributes("A"));

    private static OrderLineDraft WebPiece(string product, int line) =>
        new(null, "p-" + line, product, null, 1, 1000m, new LineAttributes("A"), ExternalLineId: "L" + line);

    /// <summary>A WhatsApp new sale of the given pieces — one Kolye when none is named.</summary>
    private static TrackedOrder Typed(
        int number,
        DateTimeOffset at,
        OrderCustomer customer,
        params string[] products
    ) =>
        TrackedOrder
            .Enter(
                number,
                at,
                customer,
                new OrderTerms(null, false, null, null),
                OrderPaymentMethod.CashOnDelivery,
                0m,
                null,
                [.. (products.Length == 0 ? [Kolye] : products).Select(Piece)],
                1,
                at
            )
            .Value;

    /// <summary>A web order of the given pieces — one Kolye when none is named.</summary>
    private static TrackedOrder Web(int number, DateTimeOffset at, OrderCustomer customer, params string[] products) =>
        TrackedOrder.Import(
            number,
            new ChannelOrder(
                "ikas-" + Guid.NewGuid().ToString("N")[..8],
                (4000 + number).ToString(CultureInfo.InvariantCulture),
                at,
                customer,
                [.. (products.Length == 0 ? [Kolye] : products).Select(WebPiece)],
                0m,
                1000m,
                OrderPaymentMethod.CashOnDelivery,
                null,
                null,
                1,
                TrackedOrderStatus.Open,
                new OrderShipment(null, null, null, null, null),
                null,
                at
            ),
            at
        );

    private static TrackedOrder Shipped(TrackedOrder order, OrderShipment shipment)
    {
        Assert.True(order.RecordShipment(shipment, shipment.ShippedAt!.Value).IsSuccess);
        return order;
    }

    private static OrderShipment Sent(DateTimeOffset at) => new("DHL", "T-1", null, at, null);

    private static OrderShipment Delivered(DateTimeOffset at) => new("DHL", "T-1", null, at, at.AddDays(1));

    private static OrderShipment Returned(DateTimeOffset at) => new("DHL", "T-2", null, at, null, at.AddDays(1));

    private static TrackedOrder Cancelled(TrackedOrder order, OrderCancelReason reason)
    {
        Assert.True(order.Cancel(order.OrderedAt, reason).IsSuccess);
        return order;
    }

    private static TrackedOrder Dismissed(TrackedOrder order)
    {
        order.DismissDuplicate(true, order.OrderedAt.AddDays(1));
        return order;
    }

    private static TrackedOrder Of(TrackedOrder order, WhatsAppCustomer record)
    {
        order.BelongTo(record);
        return order;
    }

    /// <summary>Tenant A: every case, each under a customer of its own; the default ten-day window.</summary>
    private async Task<FakeCurrentUser> TenantAAsync()
    {
        var tenant = Seeded(FakeCurrentUser.ATenant());
        var reason = await fixture.CancelReasonAsync(tenant);
        var mehmet = Customer("Mehmet Öz", 20);
        await using (var db = fixture.CreateContext(tenant))
        {
            var ayse = WhatsAppCustomer.Create(Ayse.Name, Ayse.Phone);
            var fatma = WhatsAppCustomer.Create(Fatma.Name, Fatma.Phone);
            var hande = WhatsAppCustomer.Create(Hulya.Name, Hulya.Phone);
            var can = WhatsAppCustomer.Create("Can Er", Customer("Can Er", 6).Phone);
            // A record whose name was written otherwise than its orders': its own key matches none of theirs.
            var mehmetBey = WhatsAppCustomer.Create("Mehmet Öz Bey", mehmet.Phone);
            db.WhatsAppCustomers.AddRange(
                ayse,
                fatma,
                hande,
                can,
                mehmetBey,
                WhatsAppCustomer.Create(Zeynep.Name, Zeynep.Phone),
                WhatsAppCustomer.Create(Rana.Name, Rana.Phone)
            );

            db.TrackedOrders.AddRange(
                // One purchase twice, across the channels; a third a month on.
                Of(Typed(1, Day(0), Ayse), ayse),
                Web(2, Day(3), Ayse),
                Of(Typed(3, Day(30), Ayse), ayse),
                // Ten days to the tick, written in another offset; and a tick past ten.
                Of(Typed(4, Day(0), Fatma), fatma),
                Of(Typed(5, Day(10).ToOffset(TimeSpan.FromHours(3)), Fatma), fatma),
                Of(Typed(6, Day(0), Hulya), hande),
                Of(Typed(7, Day(10).AddTicks(1), Hulya), hande),
                // Two pieces of one product; another product; an order of both.
                Web(8, Day(0), Zeynep, Kolye, Kolye),
                Web(9, Day(2), Zeynep, Bileklik),
                Web(10, Day(4), Zeynep, Bileklik, Kolye),
                // The same instant, by a web customer with no record.
                Web(11, Day(1), Customer("Elif Ak", 5)),
                Web(12, Day(1), Customer("Elif Ak", 5)),
                // Never taking part: cancelled, returned, dismissed.
                Of(Typed(13, Day(0), Customer("Can Er", 6)), can),
                Of(Cancelled(Typed(14, Day(2), Customer("Can Er", 6)), reason), can),
                Typed(15, Day(0), Customer("Deniz Ay", 7)),
                Shipped(Typed(16, Day(2), Customer("Deniz Ay", 7)), Returned(Day(3))),
                Typed(17, Day(0), Customer("Ece Su", 8)),
                Dismissed(Typed(18, Day(2), Customer("Ece Su", 8))),
                // Returned, then sent again (20, below), beside a third.
                Shipped(Typed(19, Day(0), Customer("Fikret Can", 9)), Returned(Day(1))),
                Typed(21, Day(4), Customer("Fikret Can", 9)),
                // Delivered, then repaired (23, below).
                Shipped(Typed(22, Day(0), Customer("Gül Tan", 10)), Delivered(Day(1))),
                // A cancelled order between two that pair.
                Typed(24, Day(0), Customer("Hakan Uz", 11)),
                Cancelled(Typed(25, Day(1), Customer("Hakan Uz", 11)), reason),
                Typed(26, Day(2), Customer("Hakan Uz", 11)),
                // Turkish case: İ/i and I/ı are pairs, ı/i is not, so INCI is not ınci but INCİ is.
                Typed(27, Day(0), Customer("İlker Gök", 12), "İnci Kolye"),
                Typed(28, Day(1), Customer("İlker Gök", 12), "inci kolye"),
                Typed(29, Day(0), Customer("Kaan Ece", 13), "ınci kolye"),
                Typed(30, Day(1), Customer("Kaan Ece", 13), "inci kolye"),
                Typed(31, Day(0), Customer("Leyla Nur", 14), "INCİ KOLYE"),
                Typed(32, Day(1), Customer("Leyla Nur", 14), "ınci kolye"),
                Typed(33, Day(0), Customer("Melis Su", 15), Kolye),
                Typed(34, Day(1), Customer("Melis Su", 15), "KAZIMALI KOLYE"),
                // A name clipped after a space beside the name without it.
                Typed(35, Day(0), Customer("Nur Ay", 16), Clipped),
                Typed(36, Day(1), Customer("Nur Ay", 16), Unclipped),
                // Older rows, written below: a key stored with a trailing space; a name with a leading one.
                Typed(37, Day(0), Customer("Oya Tan", 17)),
                Typed(38, Day(1), Customer("Oya Tan", 17)),
                Typed(39, Day(0), Customer("Pınar Ak", 18), Bileklik),
                Typed(40, Day(1), Customer("Pınar Ak", 18), Bileklik),
                // Shipped still counts; a web order beside a record of its phone and name.
                Shipped(Typed(41, Day(0), Rana), Sent(Day(1))),
                Web(42, Day(3), Rana),
                // Mehmet Bey's record holds an order of another spelling, which pairs with one of no record.
                Of(Typed(43, Day(0), mehmet), mehmetBey),
                Typed(44, Day(1), mehmet),
                // Width and kana count no more than case; INCI is not ınci.
                Typed(45, Day(0), Customer("Sena Er", 21), "ＫＯＬＹＥ"),
                Typed(46, Day(1), Customer("Sena Er", 21), "kolye"),
                Typed(47, Day(0), Customer("Tuna Ak", 22), "INCI KOLYE"),
                Typed(48, Day(1), Customer("Tuna Ak", 22), "ınci kolye")
            );
            await db.SaveChangesAsync();
        }

        await using (var db = fixture.CreateContext(tenant))
        {
            var returned = await db.TrackedOrders.Include(o => o.Lines).SingleAsync(o => o.Number == 19);
            db.TrackedOrders.Add(TrackedOrder.ResendOf(returned, 20, 1, Day(3)).Value);
            var delivered = await db.TrackedOrders.Include(o => o.Lines).SingleAsync(o => o.Number == 22);
            db.TrackedOrders.Add(
                TrackedOrder
                    .Enter(
                        23,
                        Day(3),
                        Customer("Gül Tan", 10),
                        new OrderTerms(null, false, null, null),
                        null,
                        0m,
                        null,
                        [Piece(Kolye)],
                        1,
                        Day(3),
                        repairOf: delivered
                    )
                    .Value
            );
            await db.SaveChangesAsync();

            var key = await IdOfAsync(db, 38);
            var name = await IdOfAsync(db, 40);
            await db.Database.ExecuteSqlAsync(
                $"UPDATE [TrackedOrders] SET [CustomerKey] = [CustomerKey] + N' ' WHERE [Id] = {key}"
            );
            await db.Database.ExecuteSqlAsync(
                $"UPDATE [TrackedOrderLines] SET [ProductName] = N' ' + [ProductName] WHERE [TrackedOrderId] = {name}"
            );
        }
        return tenant;
    }

    /// <summary>Tenant B: some of A's customers, on A's days, under a three-day window.</summary>
    private async Task<FakeCurrentUser> TenantBAsync()
    {
        var tenant = Seeded(FakeCurrentUser.ATenant());
        await using var db = fixture.CreateContext(tenant);
        var settings = OrderTrackingSettings.Start(Start);
        settings.SetChoices([], [], 3);
        db.OrderTrackingSettings.Add(settings);
        var ayse = WhatsAppCustomer.Create(Ayse.Name, Ayse.Phone);
        var fatma = WhatsAppCustomer.Create(Fatma.Name, Fatma.Phone);
        db.WhatsAppCustomers.AddRange(ayse, fatma, WhatsAppCustomer.Create(Zeynep.Name, Zeynep.Phone));
        db.TrackedOrders.AddRange(
            // Five days apart: a pair under A's window, not B's — and each within three days of A's 1 and 2.
            Of(Typed(1, Day(1), Ayse), ayse),
            Of(Typed(2, Day(6), Ayse), ayse),
            Of(Typed(3, Day(0), Fatma), fatma),
            Of(Typed(4, Day(2), Fatma), fatma),
            Typed(5, Day(0), Hulya),
            Typed(6, Day(3), Hulya),
            Web(7, Day(0), Zeynep),
            Web(8, Day(5), Zeynep)
        );
        await db.SaveChangesAsync();
        return tenant;
    }

    private static Task<int> IdOfAsync(ApplicationDbContext db, int number) =>
        db.TrackedOrders.Where(o => o.Number == number).Select(o => o.Id).SingleAsync();

    [RequiresDockerFact]
    public async Task Flagged_orders_and_each_ones_others_are_what_the_old_SQL_found()
    {
        var a = await TenantAAsync();
        var b = await TenantBAsync();

        await using (var db = fixture.CreateContext(a))
        {
            // The oracle compares under PROD's collation, and the older rows are stored as the cases say.
            Assert.Equal(
                [SqlServerFixture.Collation, SqlServerFixture.Collation, SqlServerFixture.Collation],
                await db
                    .Database.SqlQuery<string>(
                        $"""
                        SELECT CAST(DATABASEPROPERTYEX(DB_NAME(), 'Collation') AS nvarchar(128)) AS [Value]
                        UNION ALL
                        SELECT c.collation_name FROM sys.columns c
                        WHERE (c.object_id = OBJECT_ID(N'TrackedOrders') AND c.name = N'CustomerKey')
                           OR (c.object_id = OBJECT_ID(N'TrackedOrderLines') AND c.name = N'ProductName')
                        """
                    )
                    .ToListAsync()
            );
            var lines = await db
                .TrackedOrders.Where(o => o.Number == 35 || o.Number == 38 || o.Number == 40)
                .OrderBy(o => o.Number)
                .Select(o => new { o.CustomerKey, ProductName = o.Lines.Select(l => l.ProductName).First() })
                .ToListAsync();
            Assert.EndsWith(" ", lines[0].ProductName);
            Assert.EndsWith(" ", lines[1].CustomerKey);
            Assert.StartsWith(" ", lines[2].ProductName);
        }

        var found = new Dictionary<string, string>();
        foreach (var (name, tenant) in new[] { ("A", a), ("B", b) })
        {
            await using var db = fixture.CreateContext(tenant);
            var window = await OrderDuplicates.WindowAsync(db, CancellationToken.None);
            var numbers = await db.TrackedOrders.ToDictionaryAsync(o => o.Id, o => o.Number);
            var oracle = await OldPairs(db.TrackedOrders, window)
                .Select(p => new
                {
                    Order = p.Order.Id,
                    Other = new DuplicateOrderDto(p.Other.Id, p.Other.Number, p.Other.Status, p.Other.OrderedAt),
                })
                .ToListAsync();

            var flagged = await OrderDuplicates.FlaggedIdsAsync(db, window, CancellationToken.None);
            Assert.Equal(oracle.Select(p => p.Order).Distinct().Order(), flagged.Order());

            // Each order's others, asked as the list asks for a page: all the tenant's orders at once, and one by one.
            var orders = await db.TrackedOrders.AsNoTracking().ToListAsync();
            var expected = oracle
                .GroupBy(p => p.Order)
                .OrderBy(g => g.Key)
                .SelectMany(
                    g => g.Select(p => p.Other).OrderByDescending(o => o.OrderedAt).ThenByDescending(o => o.Id),
                    (g, other) => (g.Key, other)
                )
                .ToList();
            var all = await OrderDuplicates.OfAsync(db, orders, window, CancellationToken.None);
            Assert.Equal(expected, Flatten(all));
            var each = new Dictionary<int, IReadOnlyList<DuplicateOrderDto>>();
            foreach (var order in orders)
            {
                foreach (var (id, others) in await OrderDuplicates.OfAsync(db, [order], window, CancellationToken.None))
                    each[id] = others;
            }
            Assert.Equal(expected, Flatten(each));

            found[name] = string.Join(',', flagged.Select(id => numbers[id]).Order());
        }

        // What the oracle found, case by case: the seed is not vacuous.
        Assert.Equal(
            new Dictionary<string, string>
            {
                ["A"] = "1,2,4,5,8,9,10,11,12,24,26,27,28,31,32,33,34,35,36,37,38,41,42,43,44,45,46",
                ["B"] = "3,4,5,6",
            },
            found
        );
    }

    [RequiresDockerFact]
    public async Task The_customers_page_flags_the_owners_the_old_SQL_flagged()
    {
        var a = await TenantAAsync();
        var b = await TenantBAsync();

        var found = new Dictionary<string, string>();
        foreach (var (name, tenant) in new[] { ("A", a), ("B", b) })
        {
            var spy = new StatementSpy();
            await using var db = fixture.CreateContext(tenant, spy);
            var handler = new GetOrderCustomersQueryHandler(db);

            // A page: each of its customers is marked as the old owners of that page mark it — the whole tenant on one
            // page, then a page of two in the middle.
            foreach (
                var query in new[]
                {
                    new GetOrderCustomersQuery { PageSize = 50 },
                    new GetOrderCustomersQuery
                    {
                        OrderBy = "name asc",
                        PageSize = 2,
                        PageNumber = 2,
                    },
                }
            )
            {
                spy.Clear();
                var page = (await handler.Handle(query, CancellationToken.None)).Value.Items;
                // A page reads the rule for its own customers' keys, never for the whole tenant.
                var rule = spy
                    .Sent.Where(s => s.Sql.Contains("HAVING COUNT(*) > 1", StringComparison.Ordinal))
                    .ToList();
                Assert.NotEmpty(rule);
                Assert.All(
                    rule,
                    s => Assert.Contains(s.Parameters.Keys, k => k.StartsWith("customerKeys", StringComparison.Ordinal))
                );
                var owners = await OldOwnersAsync(db, page);
                Assert.Equal(page.Select(c => (c.Name, owners.Flags(c))), page.Select(c => (c.Name, c.HasDuplicates)));
            }

            // "Mükerrerler": the old owners of the whole tenant, among all its customers.
            var everyone = await db
                .WhatsAppCustomers.Select(c => new
                {
                    c.Id,
                    c.Key,
                    c.Name,
                })
                .ToListAsync();
            var tenantOwners = await OldOwnersAsync(db, null);
            var duplicatesOnly = await handler.Handle(
                new GetOrderCustomersQuery { DuplicatesOnly = true, PageSize = 50 },
                CancellationToken.None
            );
            Assert.Equal(
                everyone.Where(c => tenantOwners.Flags(c.Id, c.Key)).Select(c => c.Name).Order(),
                duplicatesOnly.Value.Items.Select(c => c.Name).Order()
            );

            found[name] = string.Join(", ", duplicatesOnly.Value.Items.Select(c => c.Name).Order());
        }

        Assert.Equal(
            new Dictionary<string, string>
            {
                ["A"] = "Ayşe Yılmaz, Fatma Demir, Mehmet Öz Bey, Rabia Kılınç, Zeynep Kaya",
                ["B"] = "Fatma Demir",
            },
            found
        );
    }

    private static List<(int, DuplicateOrderDto)> Flatten(
        IReadOnlyDictionary<int, IReadOnlyList<DuplicateOrderDto>> found
    ) => [.. found.OrderBy(f => f.Key).SelectMany(f => f.Value, (f, other) => (f.Key, other))];

    /// <summary>
    /// The rule as SQL wrote it before the engine (<c>OrderDuplicates.Pairs</c> at a3c08f68), the oracle: every
    /// counting order beside each other counting order it may duplicate, both ways.
    /// </summary>
    private static IQueryable<OldPair> OldPairs(IQueryable<TrackedOrder> orders, int windowDays)
    {
        var counting = orders.Where(o =>
            o.Kind == OrderKind.NewSale
            && o.Status != TrackedOrderStatus.Cancelled
            && o.Status != TrackedOrderStatus.Returned
            && o.DuplicateDismissedAt == null
        );
        return counting.SelectMany(
            o =>
                counting.Where(x =>
                    x.Id != o.Id
                    && x.CustomerKey == o.CustomerKey
                    && x.OrderedAt >= o.OrderedAt.AddDays(-windowDays)
                    && x.OrderedAt <= o.OrderedAt.AddDays(windowDays)
                    && x.Lines.Any(xl => o.Lines.Any(ol => ol.ProductName == xl.ProductName))
                ),
            (o, x) => new OldPair { Order = o, Other = x }
        );
    }

    private sealed class OldPair
    {
        public TrackedOrder Order { get; init; } = null!;
        public TrackedOrder Other { get; init; } = null!;
    }

    /// <summary>
    /// The customers page's owners as the old SQL read them (<c>GetOrderCustomersQueryHandler.DuplicateOwnersAsync</c>
    /// at a3c08f68): the record of each flagged WhatsApp order, and the key of each flagged web order — narrowed to the
    /// page's customers when there is a page.
    /// </summary>
    private static async Task<Owners> OldOwnersAsync(
        ApplicationDbContext db,
        IReadOnlyCollection<OrderCustomerDto>? page
    )
    {
        var pairs = OldPairs(db.TrackedOrders, await OrderDuplicates.WindowAsync(db, CancellationToken.None));
        if (page is not null)
        {
            var ids = page.Select(c => (int?)c.Id).ToList();
            var keys = page.Select(c => c.Key).ToList();
            pairs = pairs.Where(p =>
                ids.Contains(p.Order.CustomerId)
                || (p.Order.Channel == OrderChannel.Web && keys.Contains(p.Order.CustomerKey))
            );
        }
        var owners = await pairs
            .Select(p => new
            {
                p.Order.CustomerId,
                WebKey = p.Order.Channel == OrderChannel.Web ? p.Order.CustomerKey : null,
            })
            .Distinct()
            .ToListAsync();
        return new(
            [.. owners.Where(o => o.CustomerId is not null).Select(o => o.CustomerId!.Value)],
            owners.Where(o => o.WebKey is not null).Select(o => o.WebKey!).ToHashSet(StringComparer.Ordinal)
        );
    }

    private sealed record Owners(HashSet<int> Records, HashSet<string> WebKeys)
    {
        public bool Flags(int id, string key) => Records.Contains(id) || WebKeys.Contains(key);

        public bool Flags(OrderCustomerDto customer) => Flags(customer.Id, customer.Key);
    }
}
