using System.Globalization;
using KuyumSmart.Application.OrderTracking.Common;
using KuyumSmart.Application.OrderTracking.Orders.CancelTrackedOrder;
using KuyumSmart.Application.OrderTracking.Orders.GetTrackedOrder;
using KuyumSmart.Application.OrderTracking.Orders.GetTrackedOrders;
using KuyumSmart.Application.OrderTracking.Orders.ReopenTrackedOrder;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.OrderTracking;
using KuyumSmart.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;

namespace KuyumSmart.Tests.OrderTracking;

/// <summary>
/// "Siparişi geri aç" and the "Çakışma" it answers, against a real database: an order cancelled in the panel while ikas's
/// parcel has left is flagged on the list and filterable; reopening takes the cancel back — a typed order counts for its
/// customer again and gives them its door back, a web order stands where ikas says — and never one ikas cancelled too.
/// </summary>
[Collection(SqlServerCollection.Name)]
public class ReopenTrackedOrderTests(SqlServerFixture fixture)
{
    private static readonly DateTimeOffset Now = new(2026, 10, 30, 9, 0, 0, TimeSpan.Zero);

    /// <summary>When the shop cancels and reopens: after everything the seeded orders already went through.</summary>
    private static readonly DateTimeOffset Later = Now.AddDays(2);

    private static ChannelOrder Channel(int number, TrackedOrderStatus status, DateTimeOffset? changedAt = null) =>
        new(
            "ikas-" + number.ToString(CultureInfo.InvariantCulture),
            number.ToString(CultureInfo.InvariantCulture),
            Now.AddDays(-2),
            new OrderCustomer("Ayşe Yılmaz", "+905320001122", "İstanbul", "Avcılar", "Merkez mah."),
            [
                new OrderLineDraft(
                    null,
                    "p-1",
                    "Harf Kolye",
                    null,
                    1,
                    1000m,
                    new LineAttributes("A"),
                    ExternalLineId: "l-" + number.ToString(CultureInfo.InvariantCulture)
                ),
            ],
            0m,
            1000m,
            OrderPaymentMethod.CashOnDelivery,
            null,
            null,
            1,
            status,
            new OrderShipment(null, status is TrackedOrderStatus.Open ? null : "1", null, null, null),
            null,
            changedAt
        );

    /// <summary>A web order read as open, then ikas says <paramref name="ikas"/> of it.</summary>
    private static TrackedOrder Web(int number, TrackedOrderStatus ikas, bool cancelledHere)
    {
        var order = TrackedOrder.Import(number, Channel(number, TrackedOrderStatus.Open), Now);
        if (cancelledHere)
            order.Cancel(Now, "Müşteri vazgeçti");
        order.ApplyChannel(Channel(number, ikas, Now.AddDays(1)), Now.AddDays(1));
        return order;
    }

    private static TrackedOrder Typed(int number, DateTimeOffset orderedAt, string address, int purchases) =>
        TrackedOrder
            .Enter(
                number,
                orderedAt,
                new OrderCustomer("omer", "+905321234567", "Adana", "Aladağ", address),
                new OrderTerms(null, false, null, null),
                null,
                0m,
                null,
                [new OrderLineDraft(null, null, "Harf Kolye", null, 1, 1500m, new LineAttributes("O"))],
                purchases,
                Now
            )
            .Value;

    private async Task<Result> ReopenAsync(FakeCurrentUser shop, int id)
    {
        await using var write = fixture.CreateContext(shop);
        return await new ReopenTrackedOrderCommandHandler(write, new FixedTimeProvider(Later)).Handle(
            new ReopenTrackedOrderCommand(id),
            CancellationToken.None
        );
    }

    private async Task CancelAsync(FakeCurrentUser shop, int id)
    {
        await using var write = fixture.CreateContext(shop);
        var cancelled = await new CancelTrackedOrderCommandHandler(write, new FakeLocalizer(), new FixedTimeProvider(Later)).Handle(
            new CancelTrackedOrderCommand(id, "Müşteri vazgeçti"),
            CancellationToken.None
        );
        Assert.True(cancelled.IsSuccess);
    }

    private async Task<TrackedOrderDetailDto> DetailAsync(FakeCurrentUser shop, int id)
    {
        await using var read = fixture.CreateContext(shop);
        var detail = await new GetTrackedOrderQueryHandler(read, shop, new FixedTimeProvider(Now)).Handle(
            new GetTrackedOrderQuery(id),
            CancellationToken.None
        );
        return detail.Value;
    }

    private async Task<IReadOnlyList<TrackedOrderListItemDto>> ListAsync(FakeCurrentUser shop, bool conflictsOnly)
    {
        await using var read = fixture.CreateContext(shop);
        var page = await new GetTrackedOrdersQueryHandler(read, new FixedTimeProvider(Now)).Handle(
            new GetTrackedOrdersQuery { ConflictsOnly = conflictsOnly ? true : null, PageSize = 50 },
            CancellationToken.None
        );
        Assert.True(page.IsSuccess);
        return [.. page.Value.Items];
    }

    private async Task<int> SaveAsync(FakeCurrentUser shop, TrackedOrder order)
    {
        await using var db = fixture.CreateContext(shop);
        db.TrackedOrders.Add(order);
        await db.SaveChangesAsync();
        return order.Id;
    }

    [RequiresDockerFact]
    public async Task AWebOrderInConflict_IsReopened_WhereIkasSaysItStands()
    {
        var shop = FakeCurrentUser.AShop();
        var id = await SaveAsync(shop, Web(701, TrackedOrderStatus.Shipped, cancelledHere: true));

        var before = await DetailAsync(shop, id);
        Assert.True(before.Order.HasChannelConflict);
        Assert.True(before.CanReopen);

        Assert.True((await ReopenAsync(shop, id)).IsSuccess);

        var after = await DetailAsync(shop, id);
        Assert.Equal(TrackedOrderStatus.Shipped, after.Order.Status);
        Assert.False(after.Order.HasChannelConflict);
        Assert.False(after.CanReopen);
        Assert.Null(after.CancelledAt);
        Assert.Equal(TrackedOrderEventKind.Reopened, after.Events[0].Kind);
    }

    /// <summary>
    /// The list's flag and its "Çakışmalar" filter are one rule: cancelled here, and ikas has not cancelled it — still open
    /// there, shipped or delivered — not one that came back, one ikas cancelled too, one nobody cancelled, or a typed one.
    /// </summary>
    [RequiresDockerFact]
    public async Task TheListsConflictFilter_FindsOnlyTheOrdersTheRowsFlag()
    {
        var shop = FakeCurrentUser.AShop();
        await using (var db = fixture.CreateContext(shop))
        {
            var typed = Typed(7, Now.AddDays(-1), "Kapı", 1);
            typed.Cancel(Now, "Müşteri vazgeçti");
            db.TrackedOrders.AddRange(
                Web(1, TrackedOrderStatus.Shipped, cancelledHere: true),
                Web(2, TrackedOrderStatus.Open, cancelledHere: true),
                Web(3, TrackedOrderStatus.Delivered, cancelledHere: true),
                Web(4, TrackedOrderStatus.Returned, cancelledHere: true),
                Web(5, TrackedOrderStatus.Cancelled, cancelledHere: true),
                Web(6, TrackedOrderStatus.Shipped, cancelledHere: false),
                typed
            );
            await db.SaveChangesAsync();
        }

        var all = await ListAsync(shop, conflictsOnly: false);
        var filtered = await ListAsync(shop, conflictsOnly: true);

        Assert.Equal(7, all.Count);
        Assert.Equal([1, 2, 3], filtered.Select(o => o.Number).Order());
        Assert.Equal([1, 2, 3], all.Where(o => o.HasChannelConflict).Select(o => o.Number).Order());
        // The row carries ikas's own status, so the screen can tell a parcel that left from a cancel still to be made.
        Assert.Equal(
            [TrackedOrderStatus.Shipped, TrackedOrderStatus.Open, TrackedOrderStatus.Delivered],
            all.Where(o => o.HasChannelConflict).OrderBy(o => o.Number).Select(o => o.ChannelStatus)
        );
    }

    /// <summary>The drawer offers "Siparişi geri aç" as the server answers it.</summary>
    [RequiresDockerFact]
    public async Task TheDrawer_OffersReopen_OnlyForACancelledOrderIkasHasNotCancelled()
    {
        var shop = FakeCurrentUser.AShop();
        var open = await SaveAsync(shop, Typed(1, Now, "Kapı", 1));
        var cancelledTyped = Typed(2, Now, "Kapı", 2);
        cancelledTyped.Cancel(Now, "Müşteri vazgeçti");
        var cancelled = await SaveAsync(shop, cancelledTyped);
        var waiting = await SaveAsync(shop, Web(3, TrackedOrderStatus.Open, cancelledHere: true));
        var bothCancelled = await SaveAsync(shop, Web(4, TrackedOrderStatus.Cancelled, cancelledHere: true));

        Assert.False((await DetailAsync(shop, open)).CanReopen);
        Assert.True((await DetailAsync(shop, cancelled)).CanReopen);
        Assert.True((await DetailAsync(shop, waiting)).CanReopen);
        Assert.False((await DetailAsync(shop, bothCancelled)).CanReopen);
    }

    [RequiresDockerFact]
    public async Task AnOrderNotCancelled_OrCancelledAtIkasToo_IsRefused()
    {
        var shop = FakeCurrentUser.AShop();
        var open = await SaveAsync(shop, Typed(1, Now, "Kapı", 1));
        var bothCancelled = await SaveAsync(shop, Web(2, TrackedOrderStatus.Cancelled, cancelledHere: true));

        Assert.Equal(OrderTrackingErrors.NotCancelledToReopen, (await ReopenAsync(shop, open)).Error);
        Assert.Equal(OrderTrackingErrors.ChannelCancelled, (await ReopenAsync(shop, bothCancelled)).Error);

        await using var read = fixture.CreateContext(shop);
        Assert.Equal(
            TrackedOrderStatus.Cancelled,
            (await read.TrackedOrders.SingleAsync(o => o.Id == bothCancelled)).Status
        );
    }

    [RequiresDockerFact]
    public async Task AnotherShopsOrder_IsNotFound_AndStaysCancelled()
    {
        var shop = FakeCurrentUser.AShop();
        var id = await SaveAsync(shop, Web(1, TrackedOrderStatus.Shipped, cancelledHere: true));

        Assert.Equal(OrderTrackingErrors.OrderNotFound, (await ReopenAsync(FakeCurrentUser.AShop(), id)).Error);
        Assert.Equal(OrderTrackingErrors.OrderNotFound, (await ReopenAsync(shop, 123456789)).Error);

        await using var read = fixture.CreateContext(shop);
        Assert.Equal(TrackedOrderStatus.Cancelled, (await read.TrackedOrders.SingleAsync(o => o.Id == id)).Status);
    }

    /// <summary>
    /// A cancelled sale was no purchase, and reopened it is again: the customer's later order counts after it once more.
    /// </summary>
    [RequiresDockerFact]
    public async Task AReopenedSale_CountsAsAPurchaseOfItsCustomerAgain()
    {
        var shop = FakeCurrentUser.AShop();
        await using (var db = fixture.CreateContext(shop))
        {
            var customer = WhatsAppCustomer.Create("omer", "+905321234567");
            foreach (var order in new[]
            {
                Typed(901, Now.AddDays(-3), "Kapı 1", 1),
                Typed(902, Now.AddDays(-2), "Kapı 2", 2),
                Typed(903, Now.AddDays(-1), "Kapı 3", 3),
            })
            {
                order.BelongTo(customer);
                db.TrackedOrders.Add(order);
            }
            await db.SaveChangesAsync();
        }

        async Task<string> CountsAsync()
        {
            await using var read = fixture.CreateContext(shop);
            var orders = await read.TrackedOrders.OrderBy(o => o.Number).ToListAsync();
            return string.Join(',', orders.Select(o => o.CustomerOrderCount));
        }

        int second;
        await using (var find = fixture.CreateContext(shop))
            second = (await find.TrackedOrders.SingleAsync(o => o.Number == 902)).Id;

        await CancelAsync(shop, second);
        Assert.Equal("1,2,2", await CountsAsync());

        Assert.True((await ReopenAsync(shop, second)).IsSuccess);
        Assert.Equal("1,2,3", await CountsAsync());
    }

    /// <summary>
    /// The cancel handed the customer's door to their latest order still standing; reopened, the order is the latest
    /// again and its door is theirs.
    /// </summary>
    [RequiresDockerFact]
    public async Task AReopenedOrder_GivesItsDoorBackToTheCustomer()
    {
        var shop = FakeCurrentUser.AShop();
        int newest;
        await using (var db = fixture.CreateContext(shop))
        {
            var customer = WhatsAppCustomer.Create("omer", "+905321234567");
            var older = Typed(901, Now.AddDays(-5), "Eski kapı", 1);
            var latest = Typed(902, Now.AddDays(-1), "Yeni kapı", 2);
            foreach (var order in new[] { older, latest })
            {
                order.BelongTo(customer);
                db.TrackedOrders.Add(order);
            }
            customer.TakeAddressOf(older);
            customer.TakeAddressOf(latest);
            await db.SaveChangesAsync();
            newest = latest.Id;
        }

        async Task<string?> DoorAsync()
        {
            await using var read = fixture.CreateContext(shop);
            return (await read.WhatsAppCustomers.SingleAsync()).AddressLine;
        }

        await CancelAsync(shop, newest);
        Assert.Equal("Eski kapı", await DoorAsync());

        Assert.True((await ReopenAsync(shop, newest)).IsSuccess);
        Assert.Equal("Yeni kapı", await DoorAsync());
    }

    /// <summary>A customer who has since given a newer door keeps it: the reopened order is older than it.</summary>
    [RequiresDockerFact]
    public async Task AReopenedOrder_DoesNotTakeTheDoorFromANewerOne()
    {
        var shop = FakeCurrentUser.AShop();
        int older;
        await using (var db = fixture.CreateContext(shop))
        {
            var customer = WhatsAppCustomer.Create("omer", "+905321234567");
            var first = Typed(901, Now.AddDays(-5), "Eski kapı", 1);
            var second = Typed(902, Now.AddDays(-1), "Yeni kapı", 2);
            foreach (var order in new[] { first, second })
            {
                order.BelongTo(customer);
                db.TrackedOrders.Add(order);
            }
            customer.TakeAddressOf(first);
            customer.TakeAddressOf(second);
            await db.SaveChangesAsync();
            older = first.Id;
        }

        await CancelAsync(shop, older);
        Assert.True((await ReopenAsync(shop, older)).IsSuccess);

        await using var read = fixture.CreateContext(shop);
        Assert.Equal("Yeni kapı", (await read.WhatsAppCustomers.SingleAsync()).AddressLine);
    }
}
