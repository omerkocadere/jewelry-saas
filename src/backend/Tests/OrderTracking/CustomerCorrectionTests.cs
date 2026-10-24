using System.Threading.Channels;
using KuyumSmart.Application.Common.Interfaces.OrderTracking;
using KuyumSmart.Application.OrderTracking.Common;
using KuyumSmart.Application.OrderTracking.Orders.CreateTrackedOrder;
using KuyumSmart.Application.OrderTracking.Orders.UpdateTrackedOrder;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.OrderTracking;
using KuyumSmart.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;

namespace KuyumSmart.Tests.OrderTracking;

/// <summary>
/// A customer's name or phone changed on one of their WhatsApp orders. "Ahmet ornek" made "Ahmet Örnek" is the same
/// customer, spelt right on every order of theirs. Another name or phone is asked about when they have other orders:
/// the customer set right everywhere, or this order someone else's. The address stays each order's own.
/// </summary>
[Collection(SqlServerCollection.Name)]
public class CustomerCorrectionTests(SqlServerFixture fixture)
{
    private static readonly DateTimeOffset Now = new(2026, 10, 23, 9, 0, 0, TimeSpan.Zero);

    private sealed class Bus : IOrderArrivalBus
    {
        public ChannelReader<OrderArrival> Subscribe(int tenantId) => throw new NotSupportedException();

        public void Unsubscribe(int tenantId, ChannelReader<OrderArrival> reader) => throw new NotSupportedException();

        public void Publish(int tenantId, OrderArrival arrival) { }
    }

    private async Task<FakeCurrentUser> ShopAsync()
    {
        var shop = FakeCurrentUser.AShop();
        await using var db = fixture.CreateContext(shop);
        var product = OrderCatalogProduct.FromChannel("p-1");
        product.TakeChannel("Harf Kolye", null, 1000m, null, true, []);
        db.OrderCatalogProducts.Add(product);
        await db.SaveChangesAsync();
        return shop;
    }

    private async Task<int> EnterAsync(FakeCurrentUser shop, string name, string phone, string address)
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

    /// <summary>The order as it is, with another name and phone — and the shop's answer, if it gave one.</summary>
    private async Task<Result> EditAsync(
        FakeCurrentUser shop,
        int id,
        string name,
        string phone,
        CustomerChange? change = null
    )
    {
        await using var write = fixture.CreateContext(shop);
        var order = await write.TrackedOrders.AsNoTracking().Include(o => o.Lines).SingleAsync(o => o.Id == id);
        return await new UpdateTrackedOrderCommandHandler(
            write,
            new FakeLocalizer(),
            new FixedTimeProvider(Now.AddHours(1))
        ).Handle(
            new UpdateTrackedOrderCommand
            {
                Id = id,
                CustomerName = name,
                Phone = phone,
                City = order.City,
                District = order.District,
                AddressLine = order.AddressLine,
                Lines =
                [
                    .. order.Lines.Select(l => new TrackedOrderLineRequest(
                        l.Id,
                        l.CatalogProductId!.Value,
                        l.Quantity,
                        l.UnitPrice,
                        null,
                        null,
                        null,
                        null,
                        null,
                        null,
                        null,
                        false
                    )),
                ],
                CustomerChange = change,
            },
            CancellationToken.None
        );
    }

    private async Task<Dictionary<int, TrackedOrder>> OrdersAsync(FakeCurrentUser shop)
    {
        await using var read = fixture.CreateContext(shop);
        return await read.TrackedOrders.AsNoTracking().Include(o => o.Events).ToDictionaryAsync(o => o.Id);
    }

    /// <summary>Ünal Bey's case: "ahmet ornek yazılmış … ahmet örnek olarak güncellersem adamın ismi güncellenmiş olur".</summary>
    [RequiresDockerFact]
    public async Task ASpellingFix_IsTheCustomersName_OnEveryOrderOfTheirs_EachKeepingItsAddress()
    {
        var shop = await ShopAsync();
        var first = await EnterAsync(shop, "Ahmet ornek", "0532 111 22 33", "Eski kapı");
        var second = await EnterAsync(shop, "Ahmet ornek", "0532 111 22 33", "Yeni kapı");

        Assert.True((await EditAsync(shop, second, "Ahmet Örnek", "0532 111 22 33")).IsSuccess);

        var orders = await OrdersAsync(shop);
        Assert.Equal("Ahmet Örnek", orders[first].CustomerName);
        Assert.Equal("Eski kapı", orders[first].AddressLine);
        Assert.Contains(orders[first].Events, e => e.Kind == TrackedOrderEventKind.Edited && e.Detail == "Customer");
        Assert.Equal([1, 2], [orders[first].CustomerOrderCount, orders[second].CustomerOrderCount]);
    }

    /// <summary>
    /// An edit that leaves the name as it was spelt carries nothing over: "Ahmet Örnek" on the first order is not
    /// rewritten to the second's "Ahmet ornek" because the second was saved again.
    /// </summary>
    [RequiresDockerFact]
    public async Task AnEditThatKeepsTheSpelling_LeavesTheCustomersOtherOrdersAlone()
    {
        var shop = await ShopAsync();
        var first = await EnterAsync(shop, "Ahmet Örnek", "0532 111 22 33", "Kapı");
        var second = await EnterAsync(shop, "Ahmet ornek", "0532 111 22 33", "Kapı");

        Assert.True((await EditAsync(shop, second, "Ahmet ornek", "0532 111 22 33")).IsSuccess);

        var orders = await OrdersAsync(shop);
        Assert.Equal("Ahmet Örnek", orders[first].CustomerName);
        Assert.DoesNotContain(orders[first].Events, e => e.Kind == TrackedOrderEventKind.Edited);
    }

    [RequiresDockerFact]
    public async Task AnotherName_OnACustomerWithOtherOrders_IsRefused_UntilTheShopSaysWhichItIs()
    {
        var shop = await ShopAsync();
        var first = await EnterAsync(shop, "Ahmet Örnek", "0532 111 22 33", "Kapı");
        var second = await EnterAsync(shop, "Ahmet Örnek", "0532 111 22 33", "Kapı");

        var result = await EditAsync(shop, second, "Mehmet Yılmaz", "0532 111 22 33");

        Assert.Equal(OrderTrackingErrors.CustomerChangeUnstated, result.Error);
        var orders = await OrdersAsync(shop);
        Assert.Equal("Ahmet Örnek", orders[second].CustomerName);
        Assert.Equal("Ahmet Örnek", orders[first].CustomerName);
    }

    /// <summary>"Sipariş komple başka bir isim için yanlış yazılmış olabilir": only this order moves, and it is the other's first.</summary>
    [RequiresDockerFact]
    public async Task AnotherCustomer_TakesThisOrderAlone()
    {
        var shop = await ShopAsync();
        var first = await EnterAsync(shop, "Ahmet Örnek", "0532 111 22 33", "Kapı");
        var second = await EnterAsync(shop, "Ahmet Örnek", "0532 111 22 33", "Kapı");

        Assert.True(
            (await EditAsync(shop, second, "Mehmet Yılmaz", "0533 444 55 66", CustomerChange.AnotherCustomer)).IsSuccess
        );

        var orders = await OrdersAsync(shop);
        Assert.Equal("Ahmet Örnek", orders[first].CustomerName);
        Assert.Equal("+905321112233", orders[first].Phone);
        Assert.Equal("Mehmet Yılmaz", orders[second].CustomerName);
        Assert.Equal(1, orders[second].CustomerOrderCount);
    }

    /// <summary>
    /// The order taken to another customer leaves its own purchases and joins theirs, in the order they came: Ahmet's
    /// later order is his first now, and Mehmet's — after this one — his second.
    /// </summary>
    [RequiresDockerFact]
    public async Task AnotherCustomer_CountsBothCustomersAgain_InTheOrderTheyCame()
    {
        var shop = await ShopAsync();
        var first = await EnterAsync(shop, "Ahmet Örnek", "0532 111 22 33", "Kapı");
        var second = await EnterAsync(shop, "Ahmet Örnek", "0532 111 22 33", "Kapı");
        var mehmet = await EnterAsync(shop, "Mehmet Yılmaz", "0533 444 55 66", "Kapı");

        Assert.True(
            (await EditAsync(shop, first, "Mehmet Yılmaz", "0533 444 55 66", CustomerChange.AnotherCustomer)).IsSuccess
        );

        var orders = await OrdersAsync(shop);
        Assert.Equal(1, orders[second].CustomerOrderCount);
        Assert.Equal([1, 2], [orders[first].CustomerOrderCount, orders[mehmet].CustomerOrderCount]);
    }

    /// <summary>The customer set right: their orders follow the new name and phone, counted as they were.</summary>
    [RequiresDockerFact]
    public async Task ACorrection_MovesEveryWhatsAppOrderOfTheCustomer()
    {
        var shop = await ShopAsync();
        var first = await EnterAsync(shop, "Ahmet Örnek", "0532 111 22 33", "Eski kapı");
        var second = await EnterAsync(shop, "Ahmet Örnek", "0532 111 22 33", "Yeni kapı");

        Assert.True(
            (await EditAsync(shop, second, "Ahmet Örnekçi", "0532 111 22 34", CustomerChange.Correction)).IsSuccess
        );

        var orders = await OrdersAsync(shop);
        Assert.Equal("Ahmet Örnekçi", orders[first].CustomerName);
        Assert.Equal("+905321112234", orders[first].Phone);
        Assert.Equal("Eski kapı", orders[first].AddressLine);
        Assert.Equal(orders[second].CustomerKey, orders[first].CustomerKey);
        Assert.Equal([1, 2], [orders[first].CustomerOrderCount, orders[second].CustomerOrderCount]);
    }

    /// <summary>Set right to a customer the shop already has: one customer, their purchases counted again in order.</summary>
    [RequiresDockerFact]
    public async Task ACorrection_ToAnExistingCustomer_MakesOne_CountedAgain()
    {
        var shop = await ShopAsync();
        var mehmet = await EnterAsync(shop, "Mehmet Yılmaz", "0533 444 55 66", "Kapı");
        var first = await EnterAsync(shop, "Memet Yilmaz", "0533 444 55 67", "Kapı");
        var second = await EnterAsync(shop, "Memet Yilmaz", "0533 444 55 67", "Kapı");

        Assert.True(
            (await EditAsync(shop, second, "Mehmet Yılmaz", "0533 444 55 66", CustomerChange.Correction)).IsSuccess
        );

        var orders = await OrdersAsync(shop);
        Assert.Equal(
            [1, 2, 3],
            [orders[mehmet].CustomerOrderCount, orders[first].CustomerOrderCount, orders[second].CustomerOrderCount]
        );
        Assert.Single(orders.Values.Select(o => o.CustomerKey).Distinct());
    }

    /// <summary>A customer with this order only: nothing else to move, so nothing to ask.</summary>
    [RequiresDockerFact]
    public async Task AnotherName_OnACustomersOnlyOrder_NeedsNoAnswer()
    {
        var shop = await ShopAsync();
        var only = await EnterAsync(shop, "Ahmet Örnek", "0532 111 22 33", "Kapı");

        Assert.True((await EditAsync(shop, only, "Mehmet Yılmaz", "0532 111 22 33")).IsSuccess);

        Assert.Equal("Mehmet Yılmaz", (await OrdersAsync(shop))[only].CustomerName);
    }

    /// <summary>The order drawer and the edit form learn how many other WhatsApp orders the customer has.</summary>
    [RequiresDockerFact]
    public async Task TheCustomersOtherOrders_AreCounted_AnyState()
    {
        var shop = await ShopAsync();
        var first = await EnterAsync(shop, "Ahmet Örnek", "0532 111 22 33", "Kapı");
        var second = await EnterAsync(shop, "Ahmet Örnek", "0532 111 22 33", "Kapı");
        await EnterAsync(shop, "Ahmet Örnek", "0532 111 22 33", "Kapı");
        await using (var db = fixture.CreateContext(shop))
        {
            (await db.TrackedOrders.SingleAsync(o => o.Id == second)).Cancel(Now);
            await db.SaveChangesAsync();
        }

        await using var read = fixture.CreateContext(shop);
        var key = (await read.TrackedOrders.SingleAsync(o => o.Id == first)).CustomerKey;
        Assert.Equal(2, await CustomerHistory.OtherOrdersAsync(read, key, first, CancellationToken.None));
        Assert.Equal(0, await CustomerHistory.OtherOrdersAsync(read, "", first, CancellationToken.None));
    }
}
