using System.Collections.Concurrent;
using System.Data;
using System.Data.Common;
using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using KuyumSmart.Application.OrderTracking.Common;
using KuyumSmart.Domain.OrderTracking;
using KuyumSmart.Tests.TestSupport;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Xunit.Abstractions;

namespace KuyumSmart.Tests.OrderTracking;

/// <summary>
/// The duplicate rule reads the asked tenant's repeat customers, whichever tenant compiled its plans: a big tenant's
/// read under plans other tenants compiled stays within twice its reads under plans of its own (spec §4 goal 4, §9.3).
/// The SQL the rule replaced matched one tenant's orders against each other, and a small tenant's plan ran that
/// self-join once per order of the big one (#261).
/// </summary>
/// <remarks>
/// <para>Each of the rule's two statements is compiled by another tenant first. The first, the repeat customers'
/// keys, is one text for every tenant, and a 9-order tenant compiles it. The second carries one parameter per key,
/// padded, so its text, and with it its cached plan, is shared by tenants with about as many repeat customers: a tenant
/// of exactly as many and a tenth of the orders compiles it, and the test asserts the big tenant then sent those very
/// texts.</para>
/// <para>The big tenants are shaped after the spec §3 spike, itself after PROD's busiest: 4 % of orders from a customer
/// who ordered before, 1.09 pieces per order, a year of orders, 5,000, 20,000 and 80,000 orders. Kinds other than a new
/// sale are left out; like a cancelled order, they only drop out of the rule. The last has more repeat customers than
/// one statement's parameters can carry, so its keys go in batches.</para>
/// <para>The database is one of its own, since the test turns the optimizer's Enterprise-only adaptive features off for
/// the whole of it, as the spike did, and fills tenants of fixed numbers with over a hundred thousand orders. The
/// container is Developer edition, and an adaptive join would choose at run time what PROD's plan fixes at compile
/// time.</para>
/// <para>Every run reads the same pages under the same plans, whatever the machine is doing. The 5,000-order tenant
/// reads 1,357 pages under the other tenants' plans and 692 under its own, 27 inside the bound, so no page may move
/// from one run to the next. The copies hand out ids in a fixed order (<see cref="CopyAsync"/>), so each table is laid
/// out the same, and every statistic a plan is compiled on is a full scan, made before the measurement.</para>
/// </remarks>
[Collection(SqlServerCollection.Name)]
public partial class DuplicatePlanStabilityTests(SqlServerFixture fixture, ITestOutputHelper output)
{
    private const int Window = OrderTrackingSettings.DefaultDuplicateWindowDays;

    /// <summary>
    /// What a statement that builds the test's data may take. SqlClient's default, 30 s, does bound the 80,000-order
    /// copy (given 5 s, it is cut off), which takes 8 to 20 s on a quiet machine and took up to 72 s, start to end, at
    /// 100 % CPU beside other suites' SQL Server containers. The setup is not what the test measures, so it is given
    /// ten minutes: past any load, short of a hang.
    /// </summary>
    private const int SetupTimeoutSeconds = 600;

    private static readonly DateTimeOffset Start = new(2025, 10, 29, 0, 0, 0, TimeSpan.Zero);

    [RequiresDockerFact]
    public async Task Other_tenants_plans_read_a_big_tenant_within_twice_its_own()
    {
        await using var database = await OwnDatabase.FromModelAsync(fixture);
        await ExecuteAsync(
            database.ConnectionString,
            """
            ALTER DATABASE SCOPED CONFIGURATION SET BATCH_MODE_ON_ROWSTORE = OFF;
            ALTER DATABASE SCOPED CONFIGURATION SET BATCH_MODE_ADAPTIVE_JOINS = OFF;
            ALTER DATABASE SCOPED CONFIGURATION SET BATCH_MODE_MEMORY_GRANT_FEEDBACK = OFF;
            ALTER DATABASE SCOPED CONFIGURATION SET ROW_MODE_MEMORY_GRANT_FEEDBACK = OFF;
            ALTER DATABASE SCOPED CONFIGURATION SET CE_FEEDBACK = OFF;
            ALTER DATABASE SCOPED CONFIGURATION SET DOP_FEEDBACK = OFF;
            """
        );
        var small = await SeedAsync(
            database,
            1,
            SpikeShapes(1, orders: 9, products: 10, new Dictionary<int, int> { [7] = 2, [9] = 4 })
        );
        List<(Tenant Big, Tenant Compiler)> pairs = [];
        foreach (var (t, orders, products) in new[] { (2, 5_000, 100), (3, 20_000, 200), (4, 80_000, 300) })
        {
            var big = await SeedAsync(database, t, SpikeShapes(t, orders, products));
            var compiler = await SeedAsync(database, 10 + t, CompilerShapes(10 + t, big.RepeatCustomers, products));
            Assert.Equal(big.RepeatCustomers, compiler.RepeatCustomers);
            pairs.Add((big, compiler));
        }
        Assert.Equal(2, small.RepeatCustomers);

        // The rule's first read makes SQL Server create the statistics it lacks — one on DuplicateDismissedAt — from a
        // sample of its own, a different one every run. Read once by every tenant before the full scan, they are all
        // there to be scanned, and none is made while the reads are measured.
        foreach (var tenant in pairs.SelectMany(p => new[] { p.Big, p.Compiler }).Prepend(small))
            await FlaggedAsync(database, tenant);
        await ExecuteAsync(
            database.ConnectionString,
            "UPDATE STATISTICS [TrackedOrders] WITH FULLSCAN; UPDATE STATISTICS [TrackedOrderLines] WITH FULLSCAN;"
        );

        var runs = new List<(Tenant Big, Tenant Compiler, Run First, Run Compiled, Run After, Run Own)>();
        foreach (var (big, compiler) in pairs)
        {
            await FreeProcedureCacheAsync();
            var first = await FlaggedAsync(database, small);
            var compiled = await FlaggedAsync(database, compiler);
            var after = await FlaggedAsync(database, big);
            await FreeProcedureCacheAsync();
            runs.Add((big, compiler, first, compiled, after, await FlaggedAsync(database, big)));
        }

        var figures = runs.Select(r =>
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"{r.Big.Orders} orders, {r.Big.RepeatCustomers} repeat customers, {r.Own.Statements.Count - 1} "
                        + $"batch(es): {r.After.Reads} logical reads under the 9- and {r.Compiler.Orders}-order "
                        + $"tenants' plans, {r.Own.Reads} under its own ({(double)r.After.Reads / r.Own.Reads:0.00}x), "
                        + $"{(double)r.Own.Reads / r.Big.RepeatCustomers:0.0} per repeat customer"
                )
            )
            .ToList();
        foreach (var line in figures)
            output.WriteLine(line);
        Assert.All(runs, r => Assert.True(r.Own.Reads > 0, "No logical reads were counted."));
        Assert.True(runs.All(r => r.After.Reads <= 2 * r.Own.Reads), "More than twice: " + string.Join("; ", figures));
        foreach (var (_, _, first, compiled, after, own) in runs)
        {
            Assert.NotEmpty(own.Flagged);
            Assert.Equal(own.Flagged.Order(), after.Flagged.Order());
            // The plans read were the other tenants': the 9-order tenant's first statement, the compiler's second.
            Assert.Equal(first.Statements[0], after.Statements[0]);
            Assert.Equal(compiled.Statements, after.Statements);
            Assert.DoesNotContain(after.Statements, sql => sql.Contains("OPENJSON", StringComparison.Ordinal));
        }
    }

    /// <summary>A seeded tenant: its session, its orders, and its customers with two or more counting orders.</summary>
    private sealed record Tenant(FakeCurrentUser User, int Orders, int RepeatCustomers);

    /// <summary>
    /// One read of the rule: the logical reads it took, the statements it sent, and the orders it flagged.
    /// </summary>
    private sealed record Run(long Reads, IReadOnlyList<string> Statements, List<int> Flagged);

    private static async Task<Run> FlaggedAsync(OwnDatabase database, Tenant tenant)
    {
        var reads = new LogicalReads();
        await using var db = database.CreateContext(tenant.User, reads);
        var flagged = await OrderDuplicates.FlaggedIdsAsync(db, Window, CancellationToken.None);
        return new(reads.Total, reads.Statements, flagged);
    }

    /// <summary>An order of the shape: its customer, its day, where it stands, and its pieces' products.</summary>
    private sealed record Shape(
        int Number,
        DateTimeOffset OrderedAt,
        string Name,
        string Phone,
        TrackedOrderStatus Status,
        bool Dismissed,
        IReadOnlyList<string> Products
    )
    {
        public string CustomerKey => TrackedOrder.KeyOf(Name, Phone);
    }

    /// <summary>A tenant of <paramref name="orders"/> orders in the spike's shape (<see cref="ShapeOf"/>).</summary>
    private static List<Shape> SpikeShapes(
        int tenant,
        int orders,
        int products,
        IReadOnlyDictionary<int, int>? repeats = null
    ) => [.. Enumerable.Range(1, orders).Select(i => ShapeOf(tenant, i, orders, products, repeats))];

    /// <summary>
    /// A tenant of <paramref name="repeatCustomers"/> customers who ordered twice, hours apart (every other one the
    /// same product), and half as many again who ordered once: as many keys as a big tenant's, in a tenth of its
    /// orders.
    /// </summary>
    private static List<Shape> CompilerShapes(int tenant, int repeatCustomers, int products)
    {
        var orders = 2 * repeatCustomers + repeatCustomers / 2;
        return
        [
            .. Enumerable
                .Range(1, orders)
                .Select(i =>
                {
                    var customer = i <= 2 * repeatCustomers ? (i + 1) / 2 : i;
                    var product = customer % 2 == 0 ? customer : i;
                    return new Shape(
                        i,
                        Start.AddMinutes((double)i * 525_600 / orders),
                        $"Derleyen {customer}",
                        "+90533" + (Mix(tenant, customer) % 10_000_000).ToString("D7", CultureInfo.InvariantCulture),
                        TrackedOrderStatus.Open,
                        false,
                        [Product(tenant, product, products)]
                    );
                }),
        ];
    }

    /// <summary>
    /// Order <paramref name="i"/> of <paramref name="orders"/>: one every year/<paramref name="orders"/>, a few minutes
    /// of jitter; every 25th past the hundredth by a customer who ordered 1 to 90 orders before, and every other one of
    /// those of the product of the order it repeats; every 11th with a second piece; some cancelled, returned or
    /// dismissed. <paramref name="repeats"/> names other orders' customers by hand: order → the earlier order whose
    /// customer it is.
    /// </summary>
    private static Shape ShapeOf(int tenant, int i, int orders, int products, IReadOnlyDictionary<int, int>? repeats)
    {
        var customerOf = repeats is not null && repeats.TryGetValue(i, out var earlier) ? earlier : SpikeCustomerOf(i);
        List<string> pieces = [Product(tenant, customerOf != i && i % 50 == 0 ? customerOf : i, products)];
        if (i % 11 == 0)
            pieces.Add(Product(tenant, Mix(i, 7), products));
        var status = (i % 20, i % 33) switch
        {
            (3, _) => TrackedOrderStatus.Cancelled,
            (_, 5) => TrackedOrderStatus.Returned,
            _ => TrackedOrderStatus.Open,
        };
        return new(
            i,
            Start.AddMinutes((long)i * 525_600 / orders + Mix(tenant, i) % 600),
            $"Müşteri {customerOf}",
            "+90532" + (Mix(tenant, customerOf) % 10_000_000).ToString("D7", CultureInfo.InvariantCulture),
            status,
            status == TrackedOrderStatus.Open && i % 400 == 0,
            pieces
        );
    }

    /// <summary>
    /// The spike's customer of order <paramref name="i"/>: every 25th past the hundredth repeats an earlier one.
    /// </summary>
    private static int SpikeCustomerOf(int i) => i % 25 == 0 && i > 100 ? i - (1 + i / 25 % 90) : i;

    private static string Product(int tenant, int of, int products) =>
        string.Create(CultureInfo.InvariantCulture, $"Ürün {tenant}-{Mix(tenant, of) % products}");

    /// <summary>A fixed scramble of two numbers — the same every run, unlike <see cref="HashCode"/>.</summary>
    private static int Mix(int a, int b) => (int)((uint)(a * 73_856_093 ^ b * 19_349_663) % int.MaxValue);

    /// <summary>
    /// Tenant <paramref name="t"/>'s orders: the first made as an order is made, the rest copied from it — two
    /// statements, where saving five thousand orders one by one took a minute — each with its own number, day,
    /// customer, status and pieces.
    /// </summary>
    private static async Task<Tenant> SeedAsync(OwnDatabase database, int t, IReadOnlyList<Shape> shapes)
    {
        var tenant = FakeCurrentUser.OnTenant(t);
        var first = shapes[0];
        Assert.Equal((TrackedOrderStatus.Open, false, 1), (first.Status, first.Dismissed, first.Products.Count));

        int template;
        await using (var db = database.CreateContext(tenant))
        {
            var order = TrackedOrder
                .Enter(
                    first.Number,
                    first.OrderedAt,
                    new OrderCustomer(first.Name, first.Phone, "İstanbul", "Avcılar", "Merkez mah."),
                    new OrderTerms(null, false, null, null),
                    OrderPaymentMethod.CashOnDelivery,
                    0m,
                    null,
                    [new OrderLineDraft(null, null, first.Products[0], null, 1, 1000m, new LineAttributes())],
                    1,
                    first.OrderedAt
                )
                .Value;
            db.TrackedOrders.Add(order);
            await db.SaveChangesAsync();
            template = order.Id;
        }

        await using var connection = new SqlConnection(database.ConnectionString);
        await connection.OpenAsync();
        var rest = shapes.Skip(1).ToList();
        await CopyAsync(
            connection,
            "TrackedOrders",
            new Dictionary<string, string>
            {
                ["Number"] = "j.[Number]",
                ["OrderedAt"] = "j.[OrderedAt]",
                ["CustomerName"] = "j.[Name]",
                ["Phone"] = "j.[Phone]",
                ["CustomerKey"] = "j.[CustomerKey]",
                ["Status"] = "j.[Status]",
                ["DuplicateDismissedAt"] = "CASE WHEN j.[Dismissed] = 1 THEN j.[OrderedAt] END",
                ["CancelledAt"] = $"CASE WHEN j.[Status] = {(int)TrackedOrderStatus.Cancelled} THEN j.[OrderedAt] END",
                // A cancelled order holds a reason (the table's CHECK): the system's, as no entry of a list is seeded here.
                ["CancelSystemReason"] =
                    $"CASE WHEN j.[Status] = {(int)TrackedOrderStatus.Cancelled} THEN {(int)SystemCancelReason.ChannelCancelled} END",
                ["ReturnedAt"] = $"CASE WHEN j.[Status] = {(int)TrackedOrderStatus.Returned} THEN j.[OrderedAt] END",
            },
            """
            OPENJSON(@rows) WITH (
                [Number] int, [OrderedAt] datetimeoffset, [Name] nvarchar(200), [Phone] nvarchar(30),
                [CustomerKey] nvarchar(231), [Status] int, [Dismissed] bit) AS j
            CROSS JOIN [TrackedOrders] AS t
            WHERE t.[Id] = @template
            """,
            "j.[Number]",
            JsonSerializer.Serialize(
                rest.Select(s => new
                {
                    s.Number,
                    s.OrderedAt,
                    s.Name,
                    s.Phone,
                    s.CustomerKey,
                    Status = (int)s.Status,
                    s.Dismissed,
                })
            ),
            template
        );
        await CopyAsync(
            connection,
            "TrackedOrderLines",
            new Dictionary<string, string> { ["TrackedOrderId"] = "o.[Id]", ["ProductName"] = "j.[Product]" },
            """
            OPENJSON(@rows) WITH ([Number] int, [Product] nvarchar(300)) AS j
            JOIN [TrackedOrders] AS s ON s.[Id] = @template
            JOIN [TrackedOrders] AS o ON o.[TenantId] = s.[TenantId] AND o.[Number] = j.[Number]
            CROSS JOIN [TrackedOrderLines] AS t
            WHERE t.[TrackedOrderId] = @template
            """,
            "o.[Id], j.[Product]",
            JsonSerializer.Serialize(
                rest.SelectMany(s => s.Products, (s, product) => new { s.Number, Product = product })
            ),
            template
        );

        // Every order is a new sale, so those that count are the open ones not dismissed.
        var repeatCustomers = shapes
            .Where(s => s.Status == TrackedOrderStatus.Open && !s.Dismissed)
            .GroupBy(s => s.CustomerKey, StringComparer.Ordinal)
            .Count(g => g.Count() > 1);
        return new(tenant, shapes.Count, repeatCustomers);
    }

    /// <summary>
    /// Copies the template's row (<c>t</c>) once for each row of <c>@rows</c>: every column as the template has it, but
    /// those given, and the copies numbered in the order <paramref name="orderBy"/> names.
    /// </summary>
    /// <remarks>
    /// <para>An insert's <c>ORDER BY</c> fixes the order its identities are handed out in, so every run lays the table
    /// and its indexes out page for page alike. Without one, the pieces took their ids in whatever order the plan under
    /// the copy returned them, and that order was not fixed: from one run to the next, 4 or 5 pieces of the 20,000-order
    /// tenant and 120 to 124 of the 80,000-order one came before an earlier order's, and the index by order came out
    /// 945 to 960 pages.</para>
    /// <para>Given <see cref="SetupTimeoutSeconds"/>, not SqlClient's 30 s.</para>
    /// </remarks>
    private static async Task CopyAsync(
        SqlConnection connection,
        string table,
        IReadOnlyDictionary<string, string> columns,
        string from,
        string orderBy,
        string rows,
        int template
    )
    {
        var names = new List<string>();
        await using (
            var read = new SqlCommand(
                """
                SELECT name FROM sys.columns
                WHERE object_id = OBJECT_ID(@table) AND is_identity = 0 AND is_computed = 0
                ORDER BY column_id
                """,
                connection
            )
        )
        {
            read.Parameters.AddWithValue("@table", table);
            await using var reader = await read.ExecuteReaderAsync();
            while (await reader.ReadAsync())
                names.Add(reader.GetString(0));
        }
        Assert.Empty(columns.Keys.Except(names));

        await using var copy = new SqlCommand(
            $"""
            INSERT INTO [{table}] ({string.Join(", ", names.Select(n => $"[{n}]"))})
            SELECT {string.Join(", ", names.Select(n => columns.GetValueOrDefault(n, $"t.[{n}]")))}
            FROM {from}
            ORDER BY {orderBy}
            """,
            connection
        )
        {
            CommandTimeout = SetupTimeoutSeconds,
        };
        copy.Parameters.Add("@rows", SqlDbType.NVarChar, -1).Value = rows;
        copy.Parameters.AddWithValue("@template", template);
        await copy.ExecuteNonQueryAsync();
    }

    /// <remarks>The container is the tests' own, so the whole server's plans may go.</remarks>
    private Task FreeProcedureCacheAsync() =>
        ExecuteAsync(fixture.ConnectionString, "DBCC FREEPROCCACHE WITH NO_INFOMSGS;");

    private static async Task ExecuteAsync(string connectionString, string sql)
    {
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new SqlCommand(sql, connection) { CommandTimeout = SetupTimeoutSeconds };
        await command.ExecuteNonQueryAsync();
    }

    /// <summary>
    /// The logical reads, of every table and worktable, of every query the context sends: <c>SET STATISTICS IO ON</c>
    /// on its session before each, and SQL Server's message for each table read summed.
    /// </summary>
    /// <remarks>
    /// The setting is a statement of its own, so the query's text, and so its cached plan, is the app's. SQL Server
    /// sends the messages after the rows, and SqlClient raises them only for a reader moved past its results, which EF
    /// never does: the reader is moved on before it is closed, as in Microsoft's "Logging SQL Server query statistics".
    /// </remarks>
    private sealed partial class LogicalReads : DbCommandInterceptor
    {
        private readonly ConcurrentQueue<string> _statements = new();
        private long _total;

        public long Total => Interlocked.Read(ref _total);

        /// <summary>The queries sent, in order.</summary>
        public IReadOnlyList<string> Statements => [.. _statements];

        public override async ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default
        )
        {
            _statements.Enqueue(command.CommandText);
            // A pooled connection is reset when it is taken again, so the setting is said before every query.
            var connection = (SqlConnection)command.Connection!;
            connection.InfoMessage -= Count;
            connection.InfoMessage += Count;
            await using var on = connection.CreateCommand();
            on.Transaction = (SqlTransaction?)command.Transaction;
            on.CommandText = "SET STATISTICS IO ON;";
            await on.ExecuteNonQueryAsync(cancellationToken);
            return result;
        }

        public override async ValueTask<InterceptionResult> DataReaderClosingAsync(
            DbCommand command,
            DataReaderClosingEventData eventData,
            InterceptionResult result
        )
        {
            while (await eventData.DataReader.NextResultAsync())
            {
                // Moving past a result is what raises its messages; nothing in it is read.
            }
            return result;
        }

        private void Count(object sender, SqlInfoMessageEventArgs message)
        {
            foreach (SqlError line in message.Errors)
            {
                foreach (Match read in Reads().Matches(line.Message))
                    Interlocked.Add(ref _total, long.Parse(read.Groups[1].Value, CultureInfo.InvariantCulture));
            }
        }

        /// <summary>"Table 'TrackedOrders'. Scan count 1, logical reads 12, physical reads 0, …" — not the LOB
        /// reads.</summary>
        [GeneratedRegex(@"Scan count \d+, logical reads (\d+)")]
        private static partial Regex Reads();
    }
}
