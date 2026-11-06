using KuyumSmart.Application.OrderTracking.Common;
using KuyumSmart.Application.OrderTracking.Customers.GetCustomer;
using KuyumSmart.Application.OrderTracking.Customers.GetOrderCustomers;
using KuyumSmart.Domain.OrderTracking;
using KuyumSmart.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;

namespace KuyumSmart.Tests.OrderTracking;

/// <summary>
/// The customers page: each WhatsApp customer's figures — their latest order, their purchases, their returns either
/// way the orders came, all their orders — under every sort and on every page, and the drawer's the same; read from
/// their orders once, and the web returns for the page's rows only.
/// </summary>
/// <remarks>
/// Each figure was a subquery of its own over the tenant's orders, run for every customer before the page was cut, and
/// with no index to answer them SQL Server built a worktable for each: on KuyumSmartTest 12,465 pages for 25 rows, and
/// 42,725 at four times the data.
/// </remarks>
[Collection(SqlServerCollection.Name)]
public class OrderCustomersPageTests(SqlServerFixture fixture)
{
    private static readonly DateTimeOffset Now = new(2026, 10, 31, 9, 0, 0, TimeSpan.Zero);

    private const string HalilPhone = "+905321112233";

    private static TrackedOrder Typed(int number, string name, string phone, DateTimeOffset orderedAt) =>
        TrackedOrder
            .Enter(
                number,
                orderedAt,
                new OrderCustomer(name, phone, "İstanbul", "Avcılar", "Kapı " + number),
                new OrderTerms(null, false, null, null),
                null,
                0m,
                null,
                [new OrderLineDraft(null, null, "Harf Kolye", null, 1, 1000m, new LineAttributes("A"))],
                1,
                orderedAt
            )
            .Value;

    private static TrackedOrder Returned(TrackedOrder order)
    {
        order.RecordShipment(
            new OrderShipment("DHL", "1", null, order.OrderedAt, null, order.OrderedAt.AddDays(3)),
            order.OrderedAt
        );
        return order;
    }

    private static TrackedOrder Web(int number, string name, string phone, TrackedOrderStatus status) =>
        TrackedOrder.Import(
            number,
            new ChannelOrder(
                "o-" + number,
                "W" + number,
                Now.AddDays(-number),
                new OrderCustomer(name, phone, "İstanbul", "Avcılar", "Kapı"),
                [
                    new OrderLineDraft(
                        null,
                        "p-1",
                        "Kolye",
                        null,
                        1,
                        1000m,
                        new LineAttributes(),
                        ExternalLineId: "l-" + number
                    ),
                ],
                0m,
                1000m,
                OrderPaymentMethod.CashOnDelivery,
                null,
                null,
                1,
                status,
                new OrderShipment("DHL", "1", null, Now, null, status == TrackedOrderStatus.Returned ? Now : null),
                null,
                null
            ),
            Now
        );

    /// <summary>A customer record and its orders, saved as the order handlers save them.</summary>
    private async Task<int> RecordAsync(
        FakeCurrentUser tenant,
        string name,
        string phone,
        DateTimeOffset created,
        params TrackedOrder[] orders
    )
    {
        await using var db = fixture.CreateContext(tenant);
        var customer = await WhatsAppCustomers.FindOrMakeAsync(db, name, phone, CancellationToken.None);
        customer.Created = created;
        foreach (var order in orders)
        {
            order.BelongTo(customer);
            db.TrackedOrders.Add(order);
        }
        await WhatsAppCustomers.SaveAsync(db, CancellationToken.None);
        return customer.Id;
    }

    /// <summary>
    /// Four customers and the web shop's orders beside them:
    /// <list type="bullet">
    /// <item>Halil: a returned sale, an open one and a cancelled one; two returned web orders of his phone and name, one
    /// of them held on his record — no handler makes one, but the table takes it, and it is still one return — and an
    /// open web order of his.</item>
    /// <item>Gönül: a returned sale, sent again, and an open one.</item>
    /// <item>Emel: two returned sales.</item>
    /// <item>Ramazan: a record with no order yet, as recent as when it was added.</item>
    /// </list>
    /// A returned web order of someone with no record counts for no one.
    /// </summary>
    private async Task<FakeCurrentUser> TenantAsync()
    {
        var tenant = FakeCurrentUser.ATenant();
        var halil = await RecordAsync(
            tenant,
            "Halil Çetintaş",
            HalilPhone,
            Now.AddDays(-30),
            Returned(Typed(1, "Halil Çetintaş", HalilPhone, Now.AddDays(-10))),
            Typed(2, "Halil Çetintaş", HalilPhone, Now.AddDays(-3)),
            Typed(3, "Halil Çetintaş", HalilPhone, Now.AddDays(-2))
        );
        await RecordAsync(
            tenant,
            "Gönül Polat",
            "+905377770011",
            Now.AddDays(-40),
            Returned(Typed(4, "Gönül Polat", "+905377770011", Now.AddDays(-20))),
            Typed(5, "Gönül Polat", "+905377770011", Now.AddDays(-6))
        );
        await RecordAsync(
            tenant,
            "Emel Acemi",
            "+905330001122",
            Now.AddDays(-50),
            Returned(Typed(6, "Emel Acemi", "+905330001122", Now.AddDays(-15))),
            Returned(Typed(7, "Emel Acemi", "+905330001122", Now.AddDays(-12)))
        );
        await RecordAsync(tenant, "Kemal Aksoy", "+905376565840", Now.AddDays(-4));

        var reason = await fixture.CancelReasonAsync(tenant);
        await using var db = fixture.CreateContext(tenant);
        var cancelled = await db.TrackedOrders.SingleAsync(o => o.Number == 3);
        Assert.True(cancelled.Cancel(Now.AddDays(-2), reason).IsSuccess);
        var source = await db.TrackedOrders.SingleAsync(o => o.Number == 4);
        var resend = TrackedOrder.ResendOf(source, 8, 1, Now.AddDays(-5)).Value;
        resend.BelongTo(await db.WhatsAppCustomers.SingleAsync(c => c.Id == source.CustomerId));
        db.TrackedOrders.AddRange(
            resend,
            Web(11, "HALİL ÇETİNTAŞ", HalilPhone, TrackedOrderStatus.Returned),
            Web(12, "Halil Çetintaş", HalilPhone, TrackedOrderStatus.Returned),
            Web(13, "Halil Çetintaş", HalilPhone, TrackedOrderStatus.Open),
            Web(14, "Başka Biri", HalilPhone, TrackedOrderStatus.Returned)
        );
        await db.SaveChangesAsync();
        await db
            .TrackedOrders.Where(o => o.Number == 12)
            .ExecuteUpdateAsync(s => s.SetProperty(o => o.CustomerId, halil));
        return tenant;
    }

    /// <summary>A customer's figures, as the page and the drawer show them.</summary>
    private sealed record Figures(
        int Id,
        DateTimeOffset? LastOrderedAt,
        int OrderCount,
        int ReturnCount,
        int AllOrders
    );

    /// <summary>
    /// What each customer's figures are, worked out here from their orders read whole, and the time the page sorts
    /// them by.
    /// </summary>
    private async Task<List<(Figures Figures, string Name, DateTimeOffset LastActivity)>> ExpectedAsync(
        FakeCurrentUser tenant
    )
    {
        await using var db = fixture.CreateContext(tenant);
        var orders = await db.TrackedOrders.AsNoTracking().ToListAsync();
        var customers = await db.WhatsAppCustomers.AsNoTracking().ToListAsync();
        return
        [
            .. customers.Select(c =>
            {
                var theirs = orders.Where(o => o.CustomerId == c.Id).ToList();
                DateTimeOffset? last = theirs.Count == 0 ? null : theirs.Max(o => o.OrderedAt);
                // A purchase is any order not cancelled — a resend after a return too, a repair not.
                static bool Purchase(TrackedOrder o) =>
                    o.Kind != OrderKind.Repair && o.Status != TrackedOrderStatus.Cancelled;
                return (
                    new Figures(
                        c.Id,
                        last,
                        theirs.Count(Purchase)
                            + orders.Count(o =>
                                Purchase(o)
                                && o.Channel == OrderChannel.Web
                                && o.CustomerKey == c.Key
                                && o.CustomerId != c.Id
                            ),
                        orders.Count(o =>
                            o.Status == TrackedOrderStatus.Returned
                            && (o.CustomerId == c.Id || (o.Channel == OrderChannel.Web && o.CustomerKey == c.Key))
                        ),
                        theirs.Count
                    ),
                    c.Name,
                    last ?? c.Created
                );
            }),
        ];
    }

    private static Figures Of(OrderCustomerDto c) =>
        new(c.Id, c.LastOrderedAt, c.OrderCount, c.ReturnCount, c.AllOrders);

    /// <summary>
    /// Every customer's figures are their own: the latest order of any state, the purchases of either channel — every
    /// order not cancelled, a resend after a return among them, a repair not — the returns of either channel each once,
    /// and every order. Every sort the page offers, read two to a page,
    /// runs as the figures say, the id settling a tie, and the drawer reads the same figures.
    /// </summary>
    [RequiresDockerTheory]
    [InlineData(null)]
    [InlineData("lastOrderedAt asc")]
    [InlineData("name asc")]
    [InlineData("orderCount desc")]
    [InlineData("returnCount desc")]
    [InlineData("returnCount asc")]
    public async Task TheFigures_AreEachCustomersOwn_UnderEverySort(string? orderBy)
    {
        var tenant = await TenantAsync();
        var expected = await ExpectedAsync(tenant);

        var halil = expected.Single(e => e.Name == "Halil Çetintaş").Figures;
        // His returns are his sale's and the two web orders', the one on his record once. His purchases are the sale that
        // came back and the open one, the web order on his record, and the two web orders of his phone and name — five;
        // the cancelled sale and another name's web order are none of them.
        Assert.Equal(
            (Now.AddDays(-2), 5, 3, 4),
            (halil.LastOrderedAt!.Value, halil.OrderCount, halil.ReturnCount, halil.AllOrders)
        );
        var ramazan = expected.Single(e => e.Name == "Kemal Aksoy");
        Assert.Equal(new Figures(ramazan.Figures.Id, null, 0, 0, 0), ramazan.Figures);

        IEnumerable<(Figures Figures, string Name, DateTimeOffset LastActivity)> sorted = (
            orderBy ?? "lastOrderedAt desc"
        ) switch
        {
            "lastOrderedAt desc" => expected.OrderByDescending(e => e.LastActivity).ThenByDescending(e => e.Figures.Id),
            "lastOrderedAt asc" => expected.OrderBy(e => e.LastActivity).ThenBy(e => e.Figures.Id),
            "name asc" => expected.OrderBy(e => e.Name, StringComparer.Ordinal).ThenBy(e => e.Figures.Id),
            "orderCount desc" => expected
                .OrderByDescending(e => e.Figures.OrderCount)
                .ThenByDescending(e => e.Figures.Id),
            "returnCount desc" => expected
                .OrderByDescending(e => e.Figures.ReturnCount)
                .ThenByDescending(e => e.Figures.Id),
            _ => expected.OrderBy(e => e.Figures.ReturnCount).ThenBy(e => e.Figures.Id),
        };
        var all = sorted.Select(e => e.Figures).ToList();

        await using var read = fixture.CreateContext(tenant);
        var handler = new GetOrderCustomersQueryHandler(read);
        var pages = new List<OrderCustomerDto>();
        for (var number = 1; number <= 3; number++)
        {
            var page = await handler.Handle(
                new GetOrderCustomersQuery
                {
                    OrderBy = orderBy,
                    PageNumber = number,
                    PageSize = 2,
                },
                CancellationToken.None
            );
            Assert.True(page.IsSuccess);
            Assert.Equal(4, page.Value.TotalCount);
            pages.AddRange(page.Value.Items);
        }
        Assert.Equal(all, pages.Select(Of));

        foreach (var figures in all)
        {
            var drawer = await new GetWhatsAppCustomerQueryHandler(read).Handle(
                new GetWhatsAppCustomerQuery(figures.Id),
                CancellationToken.None
            );
            Assert.Equal(
                (figures.OrderCount, figures.ReturnCount, figures.AllOrders),
                (drawer.Value.OrderCount, drawer.Value.ReturnCount, drawer.Value.AllOrders)
            );
        }
    }

    /// <summary>
    /// The statement that sorts and cuts the page reads the customers' orders once, for whatever the sort needs, and the
    /// rows' own figures are read for the page's customers only, by their ids.
    /// </summary>
    [RequiresDockerFact]
    public async Task ThePage_ReadsTheirOrdersOnce_AndItsRowsByTheirIds()
    {
        var tenant = await TenantAsync();

        var spy = new StatementSpy();
        await using var read = fixture.CreateContext(tenant, spy);
        var page = await new GetOrderCustomersQueryHandler(read).Handle(
            new GetOrderCustomersQuery { PageSize = 2 },
            CancellationToken.None
        );

        Assert.True(page.IsSuccess);
        Assert.Equal(2, page.Value.Items.Count);
        var paged = Assert.Single(
            spy.Sent,
            s =>
                s.Sql.Contains("FETCH NEXT", StringComparison.Ordinal)
                && s.Sql.Contains("[WhatsAppCustomers]", StringComparison.Ordinal)
        );
        Assert.Equal(1, Occurrences(paged.Sql, "FROM [TrackedOrders]"));
        Assert.Contains("GROUP BY", paged.Sql, StringComparison.Ordinal);
        var rows = Assert.Single(spy.Sent, s => s.Sql.Contains("[w].[Id] IN (", StringComparison.Ordinal));
        Assert.DoesNotContain("FETCH NEXT", rows.Sql, StringComparison.Ordinal);
        // The record's orders, grouped once; a count by the customer's key may stand beside it, never one by the record.
        Assert.Equal(1, Occurrences(rows.Sql, "GROUP BY"));
        Assert.DoesNotMatch(@"\[CustomerId\] = \[w\]\.\[Id\]", rows.Sql);
        Assert.DoesNotMatch(@"\[CustomerId\] = \[w\]\.\[Id\]", paged.Sql);
    }

    private static int Occurrences(string text, string of)
    {
        var count = 0;
        for (
            var at = text.IndexOf(of, StringComparison.Ordinal);
            at >= 0;
            at = text.IndexOf(of, at + of.Length, StringComparison.Ordinal)
        )
            count++;
        return count;
    }
}
