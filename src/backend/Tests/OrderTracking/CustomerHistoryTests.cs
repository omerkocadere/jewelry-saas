using System.Threading.Channels;
using KuyumSmart.Application.Common.Interfaces.OrderTracking;
using KuyumSmart.Application.OrderTracking.Common;
using KuyumSmart.Application.OrderTracking.Customers.GetCustomerHistory;
using KuyumSmart.Application.OrderTracking.Customers.GetOrderCustomers;
using KuyumSmart.Application.OrderTracking.Orders.CancelTrackedOrder;
using KuyumSmart.Application.OrderTracking.Orders.CreateTrackedOrder;
using KuyumSmart.Application.OrderTracking.Orders.GetTrackedOrder;
using KuyumSmart.Application.OrderTracking.Orders.GetTrackedOrders;
using KuyumSmart.Domain.OrderTracking;
using KuyumSmart.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;

namespace KuyumSmart.Tests.OrderTracking;

/// <summary>
/// A WhatsApp customer is the same phone and the same name — Ünal Bey: "telefon numarası, isim … aynıysa aynı
/// kişidir". "asdasd" typed with Gönül's number is someone else, and their order is their first.
/// </summary>
[Collection(SqlServerCollection.Name)]
public class CustomerHistoryTests(SqlServerFixture fixture)
{
    private static readonly DateTimeOffset Now = new(2026, 10, 22, 9, 0, 0, TimeSpan.Zero);

    private sealed class Bus : IOrderArrivalBus
    {
        public ChannelReader<OrderArrival> Subscribe(int tenantId) => throw new NotSupportedException();

        public void Unsubscribe(int tenantId, ChannelReader<OrderArrival> reader) => throw new NotSupportedException();

        public void Publish(int tenantId, OrderArrival arrival) { }
    }

    private static OrderCatalogProduct Product()
    {
        var product = OrderCatalogProduct.FromChannel("p-1");
        product.TakeChannel("Harf Kolye", null, 1000m, null, true, []);
        return product;
    }

    private async Task<int> EnterAsync(
        FakeCurrentUser shop,
        string name,
        string phone,
        string address = "Çınarlı mah.",
        DateTimeOffset? orderedAt = null
    )
    {
        await using var write = fixture.CreateContext(shop);
        var product = await write.OrderCatalogProducts.FirstAsync();
        var created = await new CreateTrackedOrderCommandHandler(
            write,
            shop,
            new Bus(),
            new FakeLocalizer(),
            new FixedTimeProvider(Now)
        ).Handle(
            new CreateTrackedOrderCommand
            {
                OrderedAt = orderedAt,
                CustomerName = name,
                Phone = phone,
                City = "Kocaeli",
                District = "Derince",
                AddressLine = address,
                Lines =
                [
                    new TrackedOrderLineRequest(
                        null,
                        product.Id,
                        1,
                        1000m,
                        null,
                        null,
                        null,
                        null,
                        null,
                        null,
                        null,
                        false
                    ),
                ],
            },
            CancellationToken.None
        );
        Assert.True(created.IsSuccess);
        return created.Value;
    }

    private async Task<FakeCurrentUser> ShopAsync()
    {
        var shop = FakeCurrentUser.AShop();
        await using var db = fixture.CreateContext(shop);
        db.OrderCatalogProducts.Add(Product());
        await db.SaveChangesAsync();
        return shop;
    }

    [Fact]
    public void TheCustomerKey_IgnoresCaseMarksAndSpaces()
    {
        Assert.Equal(
            TrackedOrder.KeyOf("Gönül polat", "+905377770011"),
            TrackedOrder.KeyOf("GÖNÜL  POLAT", "+905377770011")
        );
        Assert.NotEqual(
            TrackedOrder.KeyOf("Gönül Polat", "+905377770011"),
            TrackedOrder.KeyOf("asdasd", "+905377770011")
        );
    }

    /// <summary>The 22 October case: #903 "Gönül polat", then #917 "asdasd" with the same number.</summary>
    [RequiresDockerFact]
    public async Task ASecondOrder_OfTheSameNameAndPhone_IsTheSecond_AndAnotherNameIsTheFirst()
    {
        var shop = await ShopAsync();

        await EnterAsync(shop, "Gönül polat", "0537 777 00 11");
        var again = await EnterAsync(shop, "GÖNÜL POLAT", "0537 777 00 11");
        var other = await EnterAsync(shop, "asdasd", "0537 777 00 11");

        await using var read = fixture.CreateContext(shop);
        var counts = await read.TrackedOrders.ToDictionaryAsync(o => o.Id, o => o.CustomerOrderCount);
        Assert.Equal(2, counts[again]);
        Assert.Equal(1, counts[other]);
    }

    /// <summary>A return is a return whichever way the order came: the web shop's counts as much as a typed one's.</summary>
    [RequiresDockerFact]
    public async Task AReturn_OfTheSameCustomer_IsCounted_InEitherChannel()
    {
        var shop = await ShopAsync();
        var first = await EnterAsync(shop, "Halil Çetintaş", "0532 111 22 33");
        await using (var db = fixture.CreateContext(shop))
        {
            var order = await db.TrackedOrders.SingleAsync(o => o.Id == first);
            order.RecordShipment(new OrderShipment("DHL", "1", null, Now, null, Now.AddDays(3)), Now);
            await db.SaveChangesAsync();
        }
        var second = await EnterAsync(shop, "Halil Çetintaş", "0532 111 22 33");

        await using var read = fixture.CreateContext(shop);
        var halil = await read.WhatsAppCustomers.SingleAsync();
        Assert.Equal(1, await CustomerHistory.ReturnsAsync(read, halil.Id, halil.Key, second, CancellationToken.None));
        Assert.Equal(0, await CustomerHistory.ReturnsAsync(read, halil.Id, halil.Key, first, CancellationToken.None));
    }

    /// <summary>
    /// One row per WhatsApp customer, with their latest address — what the entry form fills in when the customer is
    /// picked. A web order's customer is not one of them.
    /// </summary>
    [RequiresDockerFact]
    public async Task Customers_AreOnePerKey_WithTheLatestAddress()
    {
        var shop = await ShopAsync();
        await EnterAsync(shop, "Gönül Polat", "0537 777 00 11", "Eski adres");
        await EnterAsync(shop, "gönül polat", "0537 777 00 11", "Yeni adres");
        await EnterAsync(shop, "Kemal Aksoy", "0537 656 58 40");

        await using var read = fixture.CreateContext(shop);
        var page = await new GetOrderCustomersQueryHandler(read).Handle(
            new GetOrderCustomersQuery { SearchTerm = "gonul" },
            CancellationToken.None
        );

        var gonul = Assert.Single(page.Value.Items);
        Assert.Equal("Yeni adres", gonul.AddressLine);
        Assert.Equal("+905377770011", gonul.Phone);
        Assert.Equal(2, gonul.OrderCount);

        var all = await new GetOrderCustomersQueryHandler(read).Handle(
            new GetOrderCustomersQuery(),
            CancellationToken.None
        );
        Assert.Equal(2, all.Value.TotalCount);

        var byName = await new GetCustomerHistoryQueryHandler(read).Handle(
            new GetCustomerHistoryQuery("GÖNÜL POLAT", "05377770011"),
            CancellationToken.None
        );
        Assert.Equal(2, byName.Value.OrderCount);
    }

    /// <summary>
    /// An order typed today from last week's chat is not the customer's latest: the address picked up is the one of the
    /// order placed last, the date the list sorts by.
    /// </summary>
    [RequiresDockerFact]
    public async Task ACustomersLatestAddress_IsTheLastOrdered_NotTheLastTyped()
    {
        var shop = await ShopAsync();
        await EnterAsync(shop, "Gönül Polat", "0537 777 00 11", "Yeni adres");
        await EnterAsync(shop, "Gönül Polat", "0537 777 00 11", "Eski adres", Now.AddDays(-7));

        await using var read = fixture.CreateContext(shop);
        var page = await new GetOrderCustomersQueryHandler(read).Handle(
            new GetOrderCustomersQuery(),
            CancellationToken.None
        );

        var gonul = Assert.Single(page.Value.Items);
        Assert.Equal("Yeni adres", gonul.AddressLine);
        Assert.Equal(Now, gonul.LastOrderedAt);
    }

    /// <summary>
    /// A cancelled sale was no purchase: the customer's second order becomes their first, and the next one typed is the
    /// second — never two orders reading "2. sipariş".
    /// </summary>
    [RequiresDockerFact]
    public async Task ACancelledSale_CountsNoOneAfterIt()
    {
        var shop = await ShopAsync();
        var first = await EnterAsync(shop, "Halil Çetintaş", "0532 111 22 33", orderedAt: Now.AddDays(-2));
        var second = await EnterAsync(shop, "Halil Çetintaş", "0532 111 22 33", orderedAt: Now.AddDays(-1));

        await using (var write = fixture.CreateContext(shop))
        {
            var cancelled = await new CancelTrackedOrderCommandHandler(write, new FixedTimeProvider(Now)).Handle(
                new CancelTrackedOrderCommand(first),
                CancellationToken.None
            );
            Assert.True(cancelled.IsSuccess);
        }
        var third = await EnterAsync(shop, "Halil Çetintaş", "0532 111 22 33");

        await using var read = fixture.CreateContext(shop);
        var counts = await read.TrackedOrders.ToDictionaryAsync(o => o.Id, o => o.CustomerOrderCount);
        Assert.Equal(1, counts[first]);
        Assert.Equal(1, counts[second]);
        Assert.Equal(2, counts[third]);
    }

    /// <summary>
    /// An order saved before customers had keys has none: it belongs to no customer, and its returns are nobody's — not
    /// every other key-less order's.
    /// </summary>
    [RequiresDockerFact]
    public async Task AnOrderWithoutAKey_HasNoHistory()
    {
        var shop = await ShopAsync();
        var first = await EnterAsync(shop, "Eski Müşteri", "0532 999 88 77");
        await EnterAsync(shop, "Başka Müşteri", "0532 999 88 66");
        await using (var db = fixture.CreateContext(shop))
        {
            var order = await db.TrackedOrders.SingleAsync(o => o.Id == first);
            order.RecordShipment(new OrderShipment("DHL", "1", null, Now, null, Now.AddDays(3)), Now);
            await db.SaveChangesAsync();
            await db.TrackedOrders.ExecuteUpdateAsync(o =>
                o.SetProperty(x => x.CustomerKey, "").SetProperty(x => x.CustomerId, (int?)null)
            );
        }

        await using var read = fixture.CreateContext(shop);
        Assert.Equal(0, await CustomerHistory.ReturnsAsync(read, null, "", null, CancellationToken.None));
        Assert.Equal(0, await CustomerHistory.NewSalesBeforeAsync(read, null, null, CancellationToken.None));
    }

    /// <summary>
    /// The entry form asks of the name and phone typed: a customer whose only order came from the web shop and came back
    /// is warned of before the WhatsApp order is saved.
    /// </summary>
    [RequiresDockerFact]
    public async Task TheEntryFormsLookup_CountsAWebReturn()
    {
        var shop = await ShopAsync();
        await using (var db = fixture.CreateContext(shop))
        {
            db.TrackedOrders.Add(
                TrackedOrder.Import(
                    500,
                    new ChannelOrder(
                        "ikas-1",
                        "4410",
                        Now,
                        new OrderCustomer("Ayşe Yılmaz", "+905320001122", "İstanbul", "Avcılar", "Merkez mah."),
                        [
                            new OrderLineDraft(
                                null,
                                "p-1",
                                "Harf Kolye",
                                null,
                                1,
                                1000m,
                                new LineAttributes("A Y"),
                                ExternalLineId: "l-1"
                            ),
                        ],
                        0m,
                        1000m,
                        OrderPaymentMethod.CashOnDelivery,
                        null,
                        null,
                        1,
                        TrackedOrderStatus.Returned,
                        new OrderShipment("DHL", "1", null, Now, null),
                        null,
                        Now
                    ),
                    Now
                )
            );
            await db.SaveChangesAsync();
        }

        await using var read = fixture.CreateContext(shop);
        var history = await new GetCustomerHistoryQueryHandler(read).Handle(
            new GetCustomerHistoryQuery("ayşe yılmaz", "0532 000 11 22"),
            CancellationToken.None
        );

        Assert.Equal(1, history.Value.ReturnCount);
        Assert.Equal(0, history.Value.OrderCount);
        // The key the list narrows to, so the warning can open those orders.
        Assert.Equal(await read.TrackedOrders.Select(o => o.CustomerKey).SingleAsync(), history.Value.CustomerKey);
        // A web return with no WhatsApp record: warned of all the same, with no customer to open.
        Assert.Null(history.Value.CustomerId);
    }

    /// <summary>
    /// The edit form asks about the order's own customer: their orders are all of them, the edited one included — as the
    /// customer's drawer counts them — but its own return is no warning about them; the answer names the record and its
    /// note.
    /// </summary>
    [RequiresDockerFact]
    public async Task TheEditFormsLookup_CountsTheEditedOrder_ButNotItsOwnReturn()
    {
        var shop = await ShopAsync();
        var first = await EnterAsync(shop, "Halil Çetintaş", "0532 111 22 33");
        var second = await EnterAsync(shop, "Halil Çetintaş", "0532 111 22 33");
        await using (var db = fixture.CreateContext(shop))
        {
            (await db.TrackedOrders.SingleAsync(o => o.Id == second)).RecordShipment(
                new OrderShipment("DHL", "1", null, Now, null, Now.AddDays(3)),
                Now
            );
            (await db.WhatsAppCustomers.SingleAsync()).SetNote("Havale ister");
            await db.SaveChangesAsync();
        }

        await using var read = fixture.CreateContext(shop);
        var history = (
            await new GetCustomerHistoryQueryHandler(read).Handle(
                new GetCustomerHistoryQuery("Halil Çetintaş", "0532 111 22 33", second),
                CancellationToken.None
            )
        ).Value;

        Assert.Equal((2, 0), (history.OrderCount, history.ReturnCount));
        Assert.Equal((await read.WhatsAppCustomers.SingleAsync()).Id, history.CustomerId);
        Assert.Equal("Havale ister", history.Note);
        Assert.NotEqual(0, first);
    }

    /// <summary>
    /// The order drawer's warning reads "N sipariş / M iade": all the customer's purchases, this one included, and the
    /// returns of their other orders.
    /// </summary>
    [RequiresDockerFact]
    public async Task TheOrderDrawer_CountsTheCustomersSales_AndOtherReturns()
    {
        var shop = await ShopAsync();
        var first = await EnterAsync(shop, "Halil Çetintaş", "0532 111 22 33");
        var second = await EnterAsync(shop, "Halil Çetintaş", "0532 111 22 33");
        await EnterAsync(shop, "Halil Çetintaş", "0532 111 22 33");
        await using (var db = fixture.CreateContext(shop))
        {
            (await db.TrackedOrders.SingleAsync(o => o.Id == second)).RecordShipment(
                new OrderShipment("DHL", "1", null, Now, null, Now.AddDays(3)),
                Now
            );
            await db.SaveChangesAsync();
        }

        await using var read = fixture.CreateContext(shop);
        var detail = (
            await new GetTrackedOrderQueryHandler(read, new FixedTimeProvider(Now)).Handle(
                new GetTrackedOrderQuery(first),
                CancellationToken.None
            )
        ).Value;

        Assert.Equal((3, 1), (detail.CustomerSales, detail.CustomerReturnCount));
    }

    /// <summary>
    /// Every order names its customer to open: a WhatsApp order its own record, a web order the record of the same phone
    /// and name, a web order of no record none.
    /// </summary>
    [RequiresDockerFact]
    public async Task EveryListedOrder_NamesTheCustomerToOpen()
    {
        var shop = await ShopAsync();
        var whatsApp = await EnterAsync(shop, "Ayşe Yılmaz", "0532 000 11 22");
        await using (var db = fixture.CreateContext(shop))
        {
            db.TrackedOrders.Add(Web(501, "ikas-1", "AYŞE YILMAZ", "+905320001122"));
            db.TrackedOrders.Add(Web(502, "ikas-2", "Başka Biri", "+905320001199"));
            await db.SaveChangesAsync();
        }

        await using var read = fixture.CreateContext(shop);
        var record = (await read.WhatsAppCustomers.SingleAsync()).Id;
        var items = (
            await new GetTrackedOrdersQueryHandler(read, new FixedTimeProvider(Now)).Handle(
                new GetTrackedOrdersQuery { Statuses = [TrackedOrderStatus.Open] },
                CancellationToken.None
            )
        ).Value.Items.ToDictionary(o => o.Number);

        Assert.Equal(record, items.Values.Single(o => o.Id == whatsApp).CustomerId);
        Assert.Equal(record, items[501].CustomerId);
        Assert.Null(items[502].CustomerId);
    }

    /// <summary>
    /// A web order cancelled in the panel keeps the web shop's count of the customer's orders: it has no WhatsApp record
    /// whose orders the panel would count again.
    /// </summary>
    [RequiresDockerFact]
    public async Task AWebOrderCancelledInThePanel_KeepsTheWebShopsCount()
    {
        var shop = await ShopAsync();
        int id;
        await using (var db = fixture.CreateContext(shop))
        {
            var web = Web(503, "ikas-3", "Ayşe Yılmaz", "+905320001122", customerOrderCount: 7);
            db.TrackedOrders.Add(web);
            await db.SaveChangesAsync();
            id = web.Id;
        }

        await using (var write = fixture.CreateContext(shop))
        {
            var cancelled = await new CancelTrackedOrderCommandHandler(write, new FixedTimeProvider(Now)).Handle(
                new CancelTrackedOrderCommand(id),
                CancellationToken.None
            );
            Assert.True(cancelled.IsSuccess);
        }

        await using var read = fixture.CreateContext(shop);
        var order = await read.TrackedOrders.SingleAsync(o => o.Id == id);
        Assert.Equal((TrackedOrderStatus.Cancelled, 7), (order.Status, order.CustomerOrderCount));
    }

    private static TrackedOrder Web(
        int number,
        string externalId,
        string name,
        string phone,
        int customerOrderCount = 1
    ) =>
        TrackedOrder.Import(
            number,
            new ChannelOrder(
                externalId,
                number.ToString(System.Globalization.CultureInfo.InvariantCulture),
                Now,
                new OrderCustomer(name, phone, "İstanbul", "Avcılar", "Merkez mah."),
                [
                    new OrderLineDraft(
                        null,
                        "p-1",
                        "Harf Kolye",
                        null,
                        1,
                        1000m,
                        new LineAttributes("A"),
                        ExternalLineId: "l-" + number
                    ),
                ],
                0m,
                1000m,
                OrderPaymentMethod.CashOnDelivery,
                null,
                null,
                customerOrderCount,
                TrackedOrderStatus.Open,
                new OrderShipment(null, null, null, null, null),
                null,
                null
            ),
            Now
        );
}
