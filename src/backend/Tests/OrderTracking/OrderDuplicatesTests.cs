using KuyumSmart.Application.Common.Helpers;
using KuyumSmart.Application.Common.Models;
using KuyumSmart.Application.OrderTracking.Common;
using KuyumSmart.Application.OrderTracking.Customers.GetOrderCustomers;
using KuyumSmart.Application.OrderTracking.Orders.DismissDuplicate;
using KuyumSmart.Application.OrderTracking.Orders.ExportTrackedOrders;
using KuyumSmart.Application.OrderTracking.Orders.GetTrackedOrder;
using KuyumSmart.Application.OrderTracking.Orders.GetTrackedOrders;
using KuyumSmart.Domain.OrderTracking;
using KuyumSmart.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;

namespace KuyumSmart.Tests.OrderTracking;

/// <summary>
/// "Mükerrer olabilir": two new sales of one customer — the same phone and name — with a piece of the same product,
/// placed within the owner's window of each other, either channel, shipped ones too. A cancelled or returned order, a
/// resend, a repair and one the tenant dismissed never take part.
/// </summary>
[Collection(SqlServerCollection.Name)]
public class OrderDuplicatesTests(SqlServerFixture fixture)
{
    private static readonly DateTimeOffset Now = new(2026, 10, 26, 9, 0, 0, TimeSpan.Zero);

    /// <summary>Day 0 of every story: a month back, so each order is placed before "now".</summary>
    private static readonly DateTimeOffset Start = Now.AddDays(-30);

    private const string Kolye = "Kazımalı Kolye";
    private const string Bileklik = "Harfli Bileklik";

    private static readonly OrderCustomer Ayse = new(
        "Ayşe Yılmaz",
        "+905320001122",
        "İstanbul",
        "Avcılar",
        "Merkez mah."
    );

    /// <summary>A WhatsApp new sale of one piece, placed on the given day of the story.</summary>
    private static TrackedOrder Typed(int number, int day, string product = Kolye, OrderCustomer? customer = null) =>
        TrackedOrder
            .Enter(
                number,
                Start.AddDays(day),
                customer ?? Ayse,
                new OrderTerms(null, false, null, null),
                OrderPaymentMethod.CashOnDelivery,
                0m,
                null,
                [new OrderLineDraft(null, null, product, null, 1, 1000m, new LineAttributes("A"))],
                1,
                Start.AddDays(day)
            )
            .Value;

    /// <summary>A web order of one piece, placed on the given day of the story.</summary>
    private static TrackedOrder Web(int number, int day, string product = Kolye, OrderCustomer? customer = null) =>
        TrackedOrder.Import(
            number,
            new ChannelOrder(
                "ikas-" + Guid.NewGuid().ToString("N")[..8],
                (4000 + number).ToString(System.Globalization.CultureInfo.InvariantCulture),
                Start.AddDays(day),
                customer ?? Ayse,
                [
                    new OrderLineDraft(
                        null,
                        "p-1",
                        product,
                        null,
                        1,
                        1000m,
                        new LineAttributes("A"),
                        ExternalLineId: "L1"
                    ),
                ],
                0m,
                1000m,
                OrderPaymentMethod.CashOnDelivery,
                null,
                null,
                1,
                TrackedOrderStatus.Open,
                new OrderShipment(null, null, null, null, null),
                null,
                Start.AddDays(day)
            ),
            Start.AddDays(day)
        );

    /// <summary>A tenant holding the given orders — and the owner's duplicate window, when one is set.</summary>
    private async Task<FakeCurrentUser> TenantAsync(int? window, params TrackedOrder[] orders) =>
        await TenantOfAsync(FakeCurrentUser.ATenant(), window, orders);

    /// <summary>The same for a tenant the test already holds — one whose cancel reason the orders were cancelled with.</summary>
    private async Task<FakeCurrentUser> TenantOfAsync(FakeCurrentUser tenant, int? window, params TrackedOrder[] orders)
    {
        await using var db = fixture.CreateContext(tenant);
        if (window is { } days)
        {
            var settings = OrderTrackingSettings.Start(Start);
            settings.SetChoices([], [], days);
            db.OrderTrackingSettings.Add(settings);
        }
        db.TrackedOrders.AddRange(orders);
        await db.SaveChangesAsync();
        return tenant;
    }

    private async Task<IReadOnlyList<TrackedOrderListItemDto>> ListAsync(
        FakeCurrentUser tenant,
        GetTrackedOrdersQuery? query = null
    )
    {
        await using var read = fixture.CreateContext(tenant);
        var page = await new GetTrackedOrdersQueryHandler(read, new FixedTimeProvider(Now)).Handle(
            query ?? new GetTrackedOrdersQuery(),
            CancellationToken.None
        );
        Assert.True(page.IsSuccess);
        return [.. page.Value.Items];
    }

    /// <summary>Each order's number with the numbers it may duplicate: "1:2 2:1" — "1: 2:" when none.</summary>
    private async Task<string> DuplicatesAsync(FakeCurrentUser tenant) =>
        string.Join(
            ' ',
            (await ListAsync(tenant))
                .OrderBy(o => o.Number)
                .Select(o => $"{o.Number}:{string.Join(',', o.Duplicates.Select(d => d.Number))}")
        );

    /// <summary>The numbers the "Mükerrerler" filter brings: "1,2" — "" for none.</summary>
    private async Task<string> DuplicatesOnlyAsync(FakeCurrentUser tenant) =>
        string.Join(
            ',',
            (await ListAsync(tenant, new GetTrackedOrdersQuery { DuplicatesOnly = true })).Select(o => o.Number).Order()
        );

    private async Task<int> IdOfAsync(FakeCurrentUser tenant, int number)
    {
        await using var read = fixture.CreateContext(tenant);
        return await read.TrackedOrders.Where(o => o.Number == number).Select(o => o.Id).SingleAsync();
    }

    private async Task DismissAsync(FakeCurrentUser tenant, int number, bool dismissed)
    {
        var id = await IdOfAsync(tenant, number);
        await using var write = fixture.CreateContext(tenant);
        var result = await new DismissTrackedOrderDuplicateCommandHandler(write, new FixedTimeProvider(Now)).Handle(
            new DismissTrackedOrderDuplicateCommand(id, dismissed),
            CancellationToken.None
        );
        Assert.True(result.IsSuccess);
    }

    private async Task<TrackedOrderDetailDto> DetailAsync(FakeCurrentUser tenant, int number)
    {
        var id = await IdOfAsync(tenant, number);
        await using var read = fixture.CreateContext(tenant);
        var detail = await new GetTrackedOrderQueryHandler(read, tenant, new FixedTimeProvider(Now)).Handle(
            new GetTrackedOrderQuery(id),
            CancellationToken.None
        );
        Assert.True(detail.IsSuccess);
        return detail.Value;
    }

    [RequiresDockerFact]
    public async Task TwoOrdersOfOneCustomerAndProduct_WithinTheWindow_AreDuplicates()
    {
        // A WhatsApp order and, three days on, the same piece bought again in the web shop; someone else's order beside.
        var tenant = await TenantAsync(
            null,
            Typed(1, day: 0),
            Web(2, day: 3),
            Typed(3, day: 1, customer: Ayse with { Name = "Fatma Demir", Phone = "+905330009988" })
        );

        Assert.Equal("1:2 2:1 3:", await DuplicatesAsync(tenant));
        Assert.Equal("1,2", await DuplicatesOnlyAsync(tenant));

        // The drawer names the other order, its day and status beside its number.
        var other = Assert.Single((await DetailAsync(tenant, 1)).Order.Duplicates);
        Assert.Equal((2, TrackedOrderStatus.Open, Start.AddDays(3)), (other.Number, other.Status, other.OrderedAt));
    }

    [RequiresDockerFact]
    public async Task ShippedOrders_StillCount()
    {
        // The first went out before the second came: a duplicate placed after the first shipped is still one.
        var shipped = Typed(1, day: 0);
        Assert.True(
            shipped.RecordShipment(new OrderShipment("DHL", "T-1", null, Start.AddDays(1), null), Start).IsSuccess
        );
        var tenant = await TenantAsync(null, shipped, Web(2, day: 3));

        Assert.Equal("1:2 2:1", await DuplicatesAsync(tenant));
        Assert.Equal("1,2", await DuplicatesOnlyAsync(tenant));
    }

    [RequiresDockerFact]
    public async Task OutsideTheWindow_OrAnotherProduct_OrAnotherPhone_IsNot()
    {
        var tenant = await TenantAsync(
            null,
            Typed(1, day: 0),
            // Eleven days on: past the default ten.
            Web(2, day: 11),
            // The same day, another product.
            Typed(3, day: 0, product: Bileklik),
            // The same name and product on another phone: another person.
            Typed(4, day: 0, customer: Ayse with { Phone = "+905339998877" })
        );

        Assert.Equal("1: 2: 3: 4:", await DuplicatesAsync(tenant));
        Assert.Equal("", await DuplicatesOnlyAsync(tenant));
    }

    [RequiresDockerFact]
    public async Task CancelledReturnedResentRepairedOrDismissed_NeverCount()
    {
        static OrderShipment Returned() => new("DHL", "T-2", null, Start.AddDays(1), null, Start.AddDays(2));
        static OrderShipment Delivered() => new("DHL", "T-1", null, Start.AddDays(1), Start.AddDays(2));

        var cases = new Dictionary<string, Func<Task<FakeCurrentUser>>>
        {
            ["cancelled"] = async () =>
            {
                var tenant = FakeCurrentUser.ATenant();
                var cancelled = Typed(2, day: 3);
                Assert.True(cancelled.Cancel(Start.AddDays(3), await fixture.CancelReasonAsync(tenant)).IsSuccess);
                return await TenantOfAsync(tenant, null, Typed(1, day: 0), cancelled);
            },
            ["returned"] = async () =>
            {
                var returned = Typed(2, day: 3);
                Assert.True(returned.RecordShipment(Returned(), Start.AddDays(3)).IsSuccess);
                return await TenantAsync(null, Typed(1, day: 0), returned);
            },
            // Order 1 returned and sent again: neither the returned order nor its resend counts — 3 stands alone.
            ["resent"] = async () =>
            {
                var returned = Typed(1, day: 0);
                Assert.True(returned.RecordShipment(Returned(), Start.AddDays(2)).IsSuccess);
                var tenant = await TenantAsync(null, returned, Typed(3, day: 3));
                await using var db = fixture.CreateContext(tenant);
                var source = await db.TrackedOrders.Include(o => o.Lines).SingleAsync(o => o.Number == 1);
                db.TrackedOrders.Add(TrackedOrder.ResendOf(source, 2, 1, Start.AddDays(3)).Value);
                await db.SaveChangesAsync();
                return tenant;
            },
            // Order 1 delivered and back for a repair: the repair is a deliberate copy, never a duplicate of it.
            ["repaired"] = async () =>
            {
                var delivered = Typed(1, day: 0);
                Assert.True(delivered.RecordShipment(Delivered(), Start.AddDays(2)).IsSuccess);
                var tenant = await TenantAsync(null, delivered);
                await using var db = fixture.CreateContext(tenant);
                var source = await db.TrackedOrders.Include(o => o.Lines).SingleAsync(o => o.Number == 1);
                var repair = TrackedOrder.Enter(
                    2,
                    Start.AddDays(3),
                    Ayse,
                    new OrderTerms(null, false, null, null),
                    null,
                    0m,
                    null,
                    [new OrderLineDraft(null, null, Kolye, null, 1, 0m, new LineAttributes("A"))],
                    1,
                    Start.AddDays(3),
                    repairOf: source
                );
                db.TrackedOrders.Add(repair.Value);
                await db.SaveChangesAsync();
                return tenant;
            },
            ["dismissed"] = async () =>
            {
                var dismissed = Typed(2, day: 3);
                dismissed.DismissDuplicate(true, Start.AddDays(4));
                return await TenantAsync(null, Typed(1, day: 0), dismissed);
            },
        };

        var found = new Dictionary<string, string>();
        foreach (var (name, arrange) in cases)
        {
            var tenant = await arrange();
            found[name] = $"{await DuplicatesAsync(tenant)} | {await DuplicatesOnlyAsync(tenant)}";
        }

        Assert.Equal(
            new Dictionary<string, string>
            {
                ["cancelled"] = "1: 2: | ",
                ["returned"] = "1: 2: | ",
                ["resent"] = "1: 2: 3: | ",
                ["repaired"] = "1: 2: | ",
                ["dismissed"] = "1: 2: | ",
            },
            found
        );
    }

    [RequiresDockerFact]
    public async Task ADismissal_IsUndone()
    {
        var tenant = await TenantAsync(null, Typed(1, day: 0), Web(2, day: 3));

        await DismissAsync(tenant, 2, dismissed: true);
        // Said twice, it is one step: nothing changed the second time.
        await DismissAsync(tenant, 2, dismissed: true);
        Assert.Equal("1: 2:", await DuplicatesAsync(tenant));
        Assert.Equal(Now, (await DetailAsync(tenant, 2)).DuplicateDismissedAt);

        await DismissAsync(tenant, 2, dismissed: false);
        Assert.Equal("1:2 2:1", await DuplicatesAsync(tenant));
        var detail = await DetailAsync(tenant, 2);
        Assert.Null(detail.DuplicateDismissedAt);
        Assert.Equal(
            [TrackedOrderEventKind.DuplicateDismissed, TrackedOrderEventKind.DuplicateRestored],
            detail
                .Events.Where(e =>
                    e.Kind is TrackedOrderEventKind.DuplicateDismissed or TrackedOrderEventKind.DuplicateRestored
                )
                .Reverse()
                .Select(e => e.Kind)
        );
    }

    [RequiresDockerFact]
    public async Task TheCustomersPage_FlagsACustomerWithDuplicates()
    {
        var tenant = await CustomersTenantAsync();

        var page = await CustomersAsync(tenant, new GetOrderCustomersQuery());

        Assert.Equal(
            [("Ayşe Yılmaz", true), ("Fatma Demir", false), ("Hande Şen", true), ("Zeynep Kaya", true)],
            page.Items.Select(c => (c.Name, c.HasDuplicates)).OrderBy(c => c.Name)
        );
    }

    /// <summary>
    /// The customers page's "Mükerrerler": only the customers it flags, narrowed before the page is cut — the count and
    /// the pages are the flagged customers', not the tenant's.
    /// </summary>
    [RequiresDockerFact]
    public async Task TheCustomersPage_DuplicatesOnly_ShowsTheFlaggedCustomers_CountedAndPaged()
    {
        var tenant = await CustomersTenantAsync();

        var all = await CustomersAsync(tenant, new GetOrderCustomersQuery { DuplicatesOnly = true });
        Assert.Equal(["Ayşe Yılmaz", "Hande Şen", "Zeynep Kaya"], all.Items.Select(c => c.Name).Order());
        Assert.All(all.Items, c => Assert.True(c.HasDuplicates));
        Assert.Equal(3, all.TotalCount);

        var byName = new GetOrderCustomersQuery
        {
            DuplicatesOnly = true,
            OrderBy = "name asc",
            PageSize = 2,
        };
        var first = await CustomersAsync(tenant, byName);
        var second = await CustomersAsync(tenant, byName with { PageNumber = 2 });
        Assert.Equal((3, 2), (first.TotalCount, first.TotalPages));
        Assert.Equal(["Ayşe Yılmaz", "Hande Şen", "Zeynep Kaya"], first.Items.Concat(second.Items).Select(c => c.Name));
    }

    private async Task<PaginatedList<OrderCustomerDto>> CustomersAsync(
        FakeCurrentUser tenant,
        GetOrderCustomersQuery query
    )
    {
        await using var read = fixture.CreateContext(tenant);
        var page = await new GetOrderCustomersQueryHandler(read).Handle(query, CancellationToken.None);
        Assert.True(page.IsSuccess);
        return page.Value;
    }

    /// <summary>
    /// Ayşe's WhatsApp order and her web order are one purchase twice; Zeynep's two web orders are, though her record has
    /// no WhatsApp order; Hande's two WhatsApp orders are, with no web order beside them; Fatma has one order and nothing
    /// to compare it with.
    /// </summary>
    private async Task<FakeCurrentUser> CustomersTenantAsync()
    {
        var zeynep = Ayse with { Name = "Zeynep Kaya", Phone = "+905350001111" };
        var fatma = Ayse with { Name = "Fatma Demir", Phone = "+905330009988" };
        var hande = Ayse with { Name = "Hande Şen", Phone = "+905360002222" };
        var ayseOrder = Typed(1, day: 0);
        var fatmaOrder = Typed(4, day: 0, customer: fatma);
        TrackedOrder[] handeOrders = [Typed(6, day: 0, customer: hande), Typed(7, day: 5, customer: hande)];
        var tenant = FakeCurrentUser.ATenant();
        await using (var db = fixture.CreateContext(tenant))
        {
            var ayseRecord = WhatsAppCustomer.Create(Ayse.Name, Ayse.Phone);
            var fatmaRecord = WhatsAppCustomer.Create(fatma.Name, fatma.Phone);
            var handeRecord = WhatsAppCustomer.Create(hande.Name, hande.Phone);
            db.WhatsAppCustomers.AddRange(
                ayseRecord,
                fatmaRecord,
                handeRecord,
                WhatsAppCustomer.Create(zeynep.Name, zeynep.Phone)
            );
            ayseOrder.BelongTo(ayseRecord);
            fatmaOrder.BelongTo(fatmaRecord);
            foreach (var order in handeOrders)
                order.BelongTo(handeRecord);
            db.TrackedOrders.AddRange(
                ayseOrder,
                Web(2, day: 2),
                Web(3, day: 0, customer: zeynep),
                Web(5, day: 4, customer: zeynep),
                fatmaOrder
            );
            db.TrackedOrders.AddRange(handeOrders);
            await db.SaveChangesAsync();
        }
        return tenant;
    }

    /// <summary>The sheet the list's "Mükerrerler" filter exports holds only the orders the list shows.</summary>
    [RequiresDockerFact]
    public async Task TheExport_FollowsTheDuplicatesFilter()
    {
        var tenant = await TenantAsync(
            null,
            Typed(1, day: 0),
            Web(2, day: 3),
            Typed(3, day: 1, customer: Ayse with { Name = "Fatma Demir", Phone = "+905330009988" })
        );
        var sheet = new SheetRows();

        await using var read = fixture.CreateContext(tenant);
        var exported = await new ExportTrackedOrdersQueryHandler(
            read,
            new FakeLocalizer(),
            new FixedTimeProvider(Now),
            sheet,
            sheet
        ).Handle(new ExportTrackedOrdersQuery { DuplicatesOnly = true }, CancellationToken.None);

        Assert.True(exported.IsSuccess);
        Assert.Equal([1, 2], sheet.Numbers.Order());
    }

    /// <summary>An export builder that keeps the order number of each row it is handed, and builds nothing.</summary>
    private sealed class SheetRows : IExportBuilder
    {
        public List<int> Numbers { get; } = [];

        public byte[] Build<T>(IEnumerable<T> rows, (string Header, Func<T, object?> Selector)[] columns)
        {
            var number = columns.Single(c => c.Header == "Export.OrderTracking.Number").Selector;
            Numbers.AddRange(rows.Select(r => (int)number(r)!).Distinct());
            return [];
        }
    }

    /// <summary>
    /// The "Mükerrerler" filter reads the orders that may duplicate another first — each once, however many others it
    /// has — and the page is narrowed to them: a page of one row, with another filter beside it.
    /// </summary>
    [RequiresDockerFact]
    public async Task TheDuplicatesFilter_ReadsEachFlaggedOrderOnce_AndPagesWithTheOtherFilters()
    {
        // Three orders of one purchase, a fourth of someone else's.
        var tenant = await TenantAsync(
            null,
            Typed(1, day: 0),
            Web(2, day: 2),
            Typed(3, day: 4),
            Typed(4, day: 1, customer: Ayse with { Name = "Fatma Demir", Phone = "+905330009988" })
        );

        await using (var read = fixture.CreateContext(tenant))
        {
            var flagged = await OrderDuplicates.FlaggedIdsAsync(read, 10, CancellationToken.None);
            Assert.Equal(
                [await IdOfAsync(tenant, 1), await IdOfAsync(tenant, 2), await IdOfAsync(tenant, 3)],
                flagged.Order()
            );
        }

        var typedOnly = new GetTrackedOrdersQuery
        {
            DuplicatesOnly = true,
            Channel = OrderChannel.WhatsApp,
            PageSize = 1,
        };
        Assert.Equal([3], (await ListAsync(tenant, typedOnly)).Select(o => o.Number));
        Assert.Equal([1], (await ListAsync(tenant, typedOnly with { PageNumber = 2 })).Select(o => o.Number));
    }

    [RequiresDockerFact]
    public async Task TheOwnersWindow_IsUsed()
    {
        var tenant = await TenantAsync(2, Typed(1, day: 0), Web(2, day: 3), Typed(3, day: 5));

        // Two days: 1 and 2 are three apart, 2 and 3 two.
        Assert.Equal("1: 2:3 3:2", await DuplicatesAsync(tenant));
        Assert.Equal("2,3", await DuplicatesOnlyAsync(tenant));
    }
}
