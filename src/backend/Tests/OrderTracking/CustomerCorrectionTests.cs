using System.Threading.Channels;
using FluentValidation.TestHelper;
using KuyumSmart.Application.Common.Interfaces.OrderTracking;
using KuyumSmart.Application.OrderTracking.Common;
using KuyumSmart.Application.OrderTracking.Orders.CancelTrackedOrder;
using KuyumSmart.Application.OrderTracking.Orders.CreateTrackedOrder;
using KuyumSmart.Application.OrderTracking.Orders.ResendTrackedOrder;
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

    private async Task<FakeCurrentUser> TenantAsync()
    {
        var tenant = FakeCurrentUser.ATenant();
        await using var db = fixture.CreateContext(tenant);
        var product = OrderCatalogProduct.FromChannel("p-1");
        product.TakeChannel("Harf Kolye", null, 1000m, null, true, []);
        db.OrderCatalogProducts.Add(product);
        await db.SaveChangesAsync();
        return tenant;
    }

    private async Task<int> EnterAsync(
        FakeCurrentUser tenant,
        string name,
        string phone,
        string address,
        DateTimeOffset? orderedAt = null
    )
    {
        await using var write = fixture.CreateContext(tenant);
        var product = await write.OrderCatalogProducts.FirstAsync();
        var created = await new CreateTrackedOrderCommandHandler(
            write,
            tenant,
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
                Lines = [new TrackedOrderLineRequest(null, product.Id, 1, 1000m, null, null, false)],
            },
            CancellationToken.None
        );
        Assert.True(created.IsSuccess);
        return created.Value;
    }

    /// <summary>The order as it is, with another name and phone — and the tenant's answer, if it gave one.</summary>
    private async Task<Result> EditAsync(
        FakeCurrentUser tenant,
        int id,
        string name,
        string phone,
        CustomerChange? change = null,
        DateTimeOffset? orderedAt = null
    )
    {
        await using var write = fixture.CreateContext(tenant);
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
                        false
                    )),
                ],
                CustomerChange = change,
                OrderedAt = orderedAt,
            },
            CancellationToken.None
        );
    }

    private async Task<List<WhatsAppCustomer>> RecordsAsync(FakeCurrentUser tenant)
    {
        await using var read = fixture.CreateContext(tenant);
        return await read.WhatsAppCustomers.AsNoTracking().OrderBy(c => c.Id).ToListAsync();
    }

    private async Task<Dictionary<int, TrackedOrder>> OrdersAsync(FakeCurrentUser tenant)
    {
        await using var read = fixture.CreateContext(tenant);
        return await read.TrackedOrders.AsNoTracking().Include(o => o.Events).ToDictionaryAsync(o => o.Id);
    }

    /// <summary>Ünal Bey's case: "ahmet ornek yazılmış … ahmet örnek olarak güncellersem adamın ismi güncellenmiş olur".</summary>
    [RequiresDockerFact]
    public async Task ASpellingFix_IsTheCustomersName_OnEveryOrderOfTheirs_EachKeepingItsAddress()
    {
        var tenant = await TenantAsync();
        var first = await EnterAsync(tenant, "Ahmet ornek", "0532 111 22 33", "Eski kapı");
        var second = await EnterAsync(tenant, "Ahmet ornek", "0532 111 22 33", "Yeni kapı");

        Assert.True((await EditAsync(tenant, second, "Ahmet Örnek", "0532 111 22 33")).IsSuccess);

        var orders = await OrdersAsync(tenant);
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
        var tenant = await TenantAsync();
        var first = await EnterAsync(tenant, "Ahmet Örnek", "0532 111 22 33", "Kapı");
        var second = await EnterAsync(tenant, "Ahmet ornek", "0532 111 22 33", "Kapı");

        Assert.True((await EditAsync(tenant, second, "Ahmet ornek", "0532 111 22 33")).IsSuccess);

        var orders = await OrdersAsync(tenant);
        Assert.Equal("Ahmet Örnek", orders[first].CustomerName);
        Assert.DoesNotContain(orders[first].Events, e => e.Kind == TrackedOrderEventKind.Edited);
    }

    [RequiresDockerFact]
    public async Task AnotherName_OnACustomerWithOtherOrders_IsRefused_UntilTheTenantSaysWhichItIs()
    {
        var tenant = await TenantAsync();
        var first = await EnterAsync(tenant, "Ahmet Örnek", "0532 111 22 33", "Kapı");
        var second = await EnterAsync(tenant, "Ahmet Örnek", "0532 111 22 33", "Kapı");

        var result = await EditAsync(tenant, second, "Mehmet Yılmaz", "0532 111 22 33");

        Assert.Equal(OrderTrackingErrors.CustomerChangeUnstated, result.Error);
        var orders = await OrdersAsync(tenant);
        Assert.Equal("Ahmet Örnek", orders[second].CustomerName);
        Assert.Equal("Ahmet Örnek", orders[first].CustomerName);
    }

    /// <summary>"Sipariş komple başka bir isim için yanlış yazılmış olabilir": only this order moves, and it is the other's first.</summary>
    [RequiresDockerFact]
    public async Task AnotherCustomer_TakesThisOrderAlone()
    {
        var tenant = await TenantAsync();
        var first = await EnterAsync(tenant, "Ahmet Örnek", "0532 111 22 33", "Kapı");
        var second = await EnterAsync(tenant, "Ahmet Örnek", "0532 111 22 33", "Kapı");

        Assert.True(
            (
                await EditAsync(tenant, second, "Mehmet Yılmaz", "0533 444 55 66", CustomerChange.AnotherCustomer)
            ).IsSuccess
        );

        var orders = await OrdersAsync(tenant);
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
        var tenant = await TenantAsync();
        var first = await EnterAsync(tenant, "Ahmet Örnek", "0532 111 22 33", "Kapı");
        var second = await EnterAsync(tenant, "Ahmet Örnek", "0532 111 22 33", "Kapı");
        var mehmet = await EnterAsync(tenant, "Mehmet Yılmaz", "0533 444 55 66", "Kapı");

        Assert.True(
            (
                await EditAsync(tenant, first, "Mehmet Yılmaz", "0533 444 55 66", CustomerChange.AnotherCustomer)
            ).IsSuccess
        );

        var orders = await OrdersAsync(tenant);
        Assert.Equal(1, orders[second].CustomerOrderCount);
        Assert.Equal([1, 2], [orders[first].CustomerOrderCount, orders[mehmet].CustomerOrderCount]);
    }

    /// <summary>The customer set right: their orders follow the new name and phone, counted as they were.</summary>
    [RequiresDockerFact]
    public async Task ACorrection_MovesEveryWhatsAppOrderOfTheCustomer()
    {
        var tenant = await TenantAsync();
        var first = await EnterAsync(tenant, "Ahmet Örnek", "0532 111 22 33", "Eski kapı");
        var second = await EnterAsync(tenant, "Ahmet Örnek", "0532 111 22 33", "Yeni kapı");

        Assert.True(
            (await EditAsync(tenant, second, "Ahmet Örnekçi", "0532 111 22 34", CustomerChange.Correction)).IsSuccess
        );

        var orders = await OrdersAsync(tenant);
        Assert.Equal("Ahmet Örnekçi", orders[first].CustomerName);
        Assert.Equal("+905321112234", orders[first].Phone);
        Assert.Equal("Eski kapı", orders[first].AddressLine);
        Assert.Equal(orders[second].CustomerKey, orders[first].CustomerKey);
        Assert.Equal([1, 2], [orders[first].CustomerOrderCount, orders[second].CustomerOrderCount]);
    }

    /// <summary>Set right to a customer the tenant already has: one customer, their purchases counted again in order.</summary>
    [RequiresDockerFact]
    public async Task ACorrection_ToAnExistingCustomer_MakesOne_CountedAgain()
    {
        var tenant = await TenantAsync();
        var mehmet = await EnterAsync(tenant, "Mehmet Yılmaz", "0533 444 55 66", "Kapı");
        var first = await EnterAsync(tenant, "Memet Yilmaz", "0533 444 55 67", "Kapı");
        var second = await EnterAsync(tenant, "Memet Yilmaz", "0533 444 55 67", "Kapı");

        Assert.True(
            (await EditAsync(tenant, second, "Mehmet Yılmaz", "0533 444 55 66", CustomerChange.Correction)).IsSuccess
        );

        var orders = await OrdersAsync(tenant);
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
        var tenant = await TenantAsync();
        var only = await EnterAsync(tenant, "Ahmet Örnek", "0532 111 22 33", "Kapı");

        Assert.True((await EditAsync(tenant, only, "Mehmet Yılmaz", "0532 111 22 33")).IsSuccess);

        Assert.Equal("Mehmet Yılmaz", (await OrdersAsync(tenant))[only].CustomerName);
    }

    /// <summary>The order drawer and the edit form learn how many other WhatsApp orders the customer has.</summary>
    [RequiresDockerFact]
    public async Task TheCustomersOtherOrders_AreCounted_AnyState()
    {
        var tenant = await TenantAsync();
        var first = await EnterAsync(tenant, "Ahmet Örnek", "0532 111 22 33", "Kapı");
        var second = await EnterAsync(tenant, "Ahmet Örnek", "0532 111 22 33", "Kapı");
        await EnterAsync(tenant, "Ahmet Örnek", "0532 111 22 33", "Kapı");
        var reason = await fixture.CancelReasonAsync(tenant);
        await using (var db = fixture.CreateContext(tenant))
        {
            (await db.TrackedOrders.SingleAsync(o => o.Id == second)).Cancel(Now, reason);
            await db.SaveChangesAsync();
        }

        await using var read = fixture.CreateContext(tenant);
        var customerId = (await read.TrackedOrders.SingleAsync(o => o.Id == first)).CustomerId;
        Assert.Equal(2, await CustomerHistory.OtherOrdersAsync(read, customerId, first, CancellationToken.None));
        Assert.Equal(0, await CustomerHistory.OtherOrdersAsync(read, null, first, CancellationToken.None));
    }

    /// <summary>The first order makes the customer's record; the next one of the same phone and name finds it.</summary>
    [RequiresDockerFact]
    public async Task ANewOrder_MakesItsCustomer_AndTheNextOneFindsIt()
    {
        var tenant = await TenantAsync();
        var first = await EnterAsync(tenant, "Ahmet Örnek", "0532 111 22 33", "Kapı");
        var second = await EnterAsync(tenant, "Ahmet Örnek", "0532 111 22 33", "Kapı");

        var record = Assert.Single(await RecordsAsync(tenant));
        var orders = await OrdersAsync(tenant);
        Assert.Equal([record.Id, record.Id], [orders[first].CustomerId, orders[second].CustomerId]);
        Assert.Equal([1, 2], [orders[first].CustomerOrderCount, orders[second].CustomerOrderCount]);
        Assert.Equal(("Ahmet Örnek", "+905321112233"), (record.Name, record.Phone));
    }

    /// <summary>A known customer typed another way: the order is theirs and keeps its spelling; the record keeps its own.</summary>
    [RequiresDockerFact]
    public async Task ANewOrder_ToAKnownCustomer_KeepsItsOwnSpelling()
    {
        var tenant = await TenantAsync();
        await EnterAsync(tenant, "Ahmet Örnek", "0532 111 22 33", "Kapı");
        var second = await EnterAsync(tenant, "ahmet ornek", "0532 111 22 33", "Kapı");

        var record = Assert.Single(await RecordsAsync(tenant));
        Assert.Equal("Ahmet Örnek", record.Name);
        Assert.Equal("ahmet ornek", (await OrdersAsync(tenant))[second].CustomerName);
    }

    /// <summary>An order typed today from last week's chat holds last week's address — not the customer's latest.</summary>
    [RequiresDockerFact]
    public async Task ABackdatedOrder_DoesNotReplaceANewerAddress()
    {
        var tenant = await TenantAsync();
        await EnterAsync(tenant, "Ahmet Örnek", "0532 111 22 33", "Yeni kapı");
        await EnterAsync(tenant, "Ahmet Örnek", "0532 111 22 33", "Eski kapı", Now.AddDays(-7));

        Assert.Equal("Yeni kapı", Assert.Single(await RecordsAsync(tenant)).AddressLine);
    }

    /// <summary>A returned web order sent again on WhatsApp: its customer becomes a WhatsApp customer.</summary>
    [RequiresDockerFact]
    public async Task AResendOfAWebOrder_MakesAWhatsAppCustomer()
    {
        var tenant = await TenantAsync();
        int webId;
        await using (var db = fixture.CreateContext(tenant))
        {
            var web = TrackedOrder.Import(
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
                    new OrderShipment("DHL", "1", null, Now, null, Now),
                    null,
                    null
                ),
                Now
            );
            db.TrackedOrders.Add(web);
            await db.SaveChangesAsync();
            webId = web.Id;
        }

        await using (var write = fixture.CreateContext(tenant))
        {
            var resent = await new ResendTrackedOrderCommandHandler(
                write,
                tenant,
                new Bus(),
                new FixedTimeProvider(Now.AddDays(1))
            ).Handle(new ResendTrackedOrderCommand(webId), CancellationToken.None);
            Assert.True(resent.IsSuccess);
        }

        var record = Assert.Single(await RecordsAsync(tenant));
        Assert.Equal("Ayşe Yılmaz", record.Name);
        var orders = await OrdersAsync(tenant);
        Assert.Null(orders[webId].CustomerId);
        Assert.Equal(record.Id, Assert.Single(orders.Values, o => o.Id != webId).CustomerId);
    }

    /// <summary>An order saved before customers were records belongs to none until it is edited.</summary>
    [RequiresDockerFact]
    public async Task AnOldOrderWithoutACustomer_IsLinkedWhenEdited()
    {
        var tenant = await TenantAsync();
        var old = await EnterAsync(tenant, "Ahmet Örnek", "0532 111 22 33", "Kapı");
        await using (var db = fixture.CreateContext(tenant))
        {
            await db.TrackedOrders.ExecuteUpdateAsync(o => o.SetProperty(x => x.CustomerId, (int?)null));
            await db.WhatsAppCustomers.ExecuteDeleteAsync();
        }

        Assert.True((await EditAsync(tenant, old, "Ahmet Örnek", "0532 111 22 33")).IsSuccess);

        var record = Assert.Single(await RecordsAsync(tenant));
        Assert.Equal(record.Id, (await OrdersAsync(tenant))[old].CustomerId);
    }

    /// <summary>"Bu sipariş başka bir müşterinin": two records, the order on the other one.</summary>
    [RequiresDockerFact]
    public async Task AnotherCustomer_PutsTheOrderOnAnotherRecord()
    {
        var tenant = await TenantAsync();
        var first = await EnterAsync(tenant, "Ahmet Örnek", "0532 111 22 33", "Kapı");
        var second = await EnterAsync(tenant, "Ahmet Örnek", "0532 111 22 33", "Kapı");

        Assert.True(
            (
                await EditAsync(tenant, second, "Mehmet Yılmaz", "0533 444 55 66", CustomerChange.AnotherCustomer)
            ).IsSuccess
        );

        var records = await RecordsAsync(tenant);
        Assert.Equal(2, records.Count);
        var orders = await OrdersAsync(tenant);
        Assert.Equal(records.Single(r => r.Name == "Ahmet Örnek").Id, orders[first].CustomerId);
        Assert.Equal(records.Single(r => r.Name == "Mehmet Yılmaz").Id, orders[second].CustomerId);
    }

    /// <summary>"Müşterinin bilgisini düzelt" to a customer the tenant has: one record left, holding every order.</summary>
    [RequiresDockerFact]
    public async Task ACorrection_ToAnExistingCustomer_LeavesOneRecord()
    {
        var tenant = await TenantAsync();
        var mehmet = await EnterAsync(tenant, "Mehmet Yılmaz", "0533 444 55 66", "Kapı");
        var first = await EnterAsync(tenant, "Memet Yilmaz", "0533 444 55 67", "Kapı");
        var second = await EnterAsync(tenant, "Memet Yilmaz", "0533 444 55 67", "Kapı");

        Assert.True(
            (await EditAsync(tenant, second, "Mehmet Yılmaz", "0533 444 55 66", CustomerChange.Correction)).IsSuccess
        );

        var record = Assert.Single(await RecordsAsync(tenant));
        var orders = await OrdersAsync(tenant);
        Assert.All(new[] { mehmet, first, second }, id => Assert.Equal(record.Id, orders[id].CustomerId));
    }

    /// <summary>
    /// A shared family phone: Ayşe's latest order was really Fatma's. Moved away, it takes its door with it — Ayşe's next
    /// order is offered her own latest address again.
    /// </summary>
    [RequiresDockerFact]
    public async Task AnotherCustomer_GivesTheAddressBack()
    {
        var tenant = await TenantAsync();
        await EnterAsync(tenant, "Ayşe Yılmaz", "0532 111 22 33", "Ayşe kapısı", Now.AddDays(-1));
        var second = await EnterAsync(tenant, "Ayşe Yılmaz", "0532 111 22 33", "Fatma kapısı");

        Assert.True(
            (
                await EditAsync(tenant, second, "Fatma Yılmaz", "0532 111 22 33", CustomerChange.AnotherCustomer)
            ).IsSuccess
        );

        var records = await RecordsAsync(tenant);
        Assert.Equal("Ayşe kapısı", records.Single(r => r.Name == "Ayşe Yılmaz").AddressLine);
        Assert.Equal("Fatma kapısı", records.Single(r => r.Name == "Fatma Yılmaz").AddressLine);
    }

    /// <summary>The wrong door typed on an order then cancelled: the customer keeps the door they had.</summary>
    [RequiresDockerFact]
    public async Task ACancelledOrder_GivesTheAddressBack()
    {
        var tenant = await TenantAsync();
        await EnterAsync(tenant, "Ahmet Örnek", "0532 111 22 33", "Doğru kapı", Now.AddDays(-1));
        var mistake = await EnterAsync(tenant, "Ahmet Örnek", "0532 111 22 33", "Yanlış kapı");

        await using (var write = fixture.CreateContext(tenant))
        {
            var cancelled = await new CancelTrackedOrderCommandHandler(
                write,
                new FakeLocalizer(),
                new FixedTimeProvider(Now)
            ).Handle(new CancelTrackedOrderCommand(mistake, "Müşteri vazgeçti"), CancellationToken.None);
            Assert.True(cancelled.IsSuccess);
        }

        Assert.Equal("Doğru kapı", Assert.Single(await RecordsAsync(tenant)).AddressLine);
    }

    /// <summary>"Bu sipariş başka bir müşterinin" on a customer's only order: nothing else to leave — the record is edited.</summary>
    [RequiresDockerFact]
    public async Task AnotherCustomer_OnACustomersOnlyOrder_EditsTheRecord()
    {
        var tenant = await TenantAsync();
        var only = await EnterAsync(tenant, "Ahmet Örnek", "0532 111 22 33", "Kapı");

        Assert.True(
            (await EditAsync(tenant, only, "Mehmet Yılmaz", "0533 444 55 66", CustomerChange.AnotherCustomer)).IsSuccess
        );

        Assert.Equal("Mehmet Yılmaz", Assert.Single(await RecordsAsync(tenant)).Name);
    }

    /// <summary>
    /// The day an order was placed, set right on an edit: the order takes it, says so in its history, and the customer's
    /// orders are counted again by their days.
    /// </summary>
    [RequiresDockerFact]
    public async Task AnEditedOrderDay_IsTaken_AndTheCustomersOrdersAreCountedAgain()
    {
        var tenant = await TenantAsync();
        var first = await EnterAsync(tenant, "Ayşe Yılmaz", "0532 000 11 22", "Kapı 1", Now.AddDays(-3));
        var second = await EnterAsync(tenant, "Ayşe Yılmaz", "0532 000 11 22", "Kapı 1", Now.AddDays(-1));

        var earlier = Now.AddDays(-5);
        Assert.True((await EditAsync(tenant, second, "Ayşe Yılmaz", "0532 000 11 22", orderedAt: earlier)).IsSuccess);

        var orders = await OrdersAsync(tenant);
        Assert.Equal(earlier, orders[second].OrderedAt);
        Assert.Equal((1, 2), (orders[second].CustomerOrderCount, orders[first].CustomerOrderCount));
        Assert.Contains(
            orders[second].Events,
            e => e.Kind == TrackedOrderEventKind.Edited && e.Detail!.Contains("Order")
        );
    }

    /// <summary>An order is never moved to a day to come.</summary>
    [RequiresDockerFact]
    public async Task AnOrderDayToCome_IsRefused()
    {
        await using var db = fixture.CreateContext(await TenantAsync());
        (
            await new UpdateTrackedOrderCommandValidator(
                new FakeLocalizer(),
                new FixedTimeProvider(Now),
                db
            ).TestValidateAsync(new UpdateTrackedOrderCommand { OrderedAt = Now.AddDays(1) })
        ).ShouldHaveValidationErrorFor(x => x.OrderedAt);
    }
}
