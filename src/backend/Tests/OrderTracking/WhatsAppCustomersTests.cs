using KuyumSmart.Application.OrderTracking.Common;
using KuyumSmart.Domain.OrderTracking;
using KuyumSmart.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;

namespace KuyumSmart.Tests.OrderTracking;

/// <summary>
/// The one place a WhatsApp customer is found or made, renamed with their orders, or joined to another record — and
/// where two saves making the same new customer at once end as one.
/// </summary>
[Collection(SqlServerCollection.Name)]
public class WhatsAppCustomersTests(SqlServerFixture fixture)
{
    private static readonly DateTimeOffset Now = new(2026, 10, 24, 9, 0, 0, TimeSpan.Zero);

    private static TrackedOrder Order(int number, string name, string phone, DateTimeOffset at) =>
        TrackedOrder
            .Enter(
                number,
                at,
                new OrderCustomer(name, phone, "İstanbul", "Avcılar", "Kapı " + number),
                new OrderTerms(null, false, null, null),
                null,
                0m,
                null,
                [new OrderLineDraft(null, null, "Harf Kolye", null, 1, 1000m, new LineAttributes("A"))],
                1,
                Now
            )
            .Value;

    private static TrackedOrder WebOrder(int number, string name, string phone, TrackedOrderStatus status) =>
        TrackedOrder.Import(
            number,
            new ChannelOrder(
                "o-" + number,
                "W" + number,
                Now,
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

    /// <summary>Orders saved to a customer record, as the order handlers will do.</summary>
    private async Task<int> RecordAsync(FakeCurrentUser tenant, string name, string phone, params TrackedOrder[] orders)
    {
        await using var db = fixture.CreateContext(tenant);
        var customer = await WhatsAppCustomers.FindOrMakeAsync(db, name, phone, CancellationToken.None);
        foreach (var order in orders)
        {
            order.BelongTo(customer);
            db.TrackedOrders.Add(order);
        }
        await WhatsAppCustomers.SaveAsync(db, CancellationToken.None);
        return customer.Id;
    }

    [RequiresDockerFact]
    public async Task FindOrMake_FindsByTheFoldedKey()
    {
        var tenant = FakeCurrentUser.ATenant();
        var id = await RecordAsync(tenant, "Ahmet Örnek", "+905321112233");

        await using var db = fixture.CreateContext(tenant);
        var found = await WhatsAppCustomers.FindOrMakeAsync(
            db,
            "ahmet  ornek",
            "+905321112233",
            CancellationToken.None
        );

        Assert.Equal(id, found.Id);
        Assert.Equal("Ahmet Örnek", found.Name);
    }

    [RequiresDockerFact]
    public async Task FindOrMake_MakesAnUnsavedRecord_WhenNoneMatches()
    {
        var tenant = FakeCurrentUser.ATenant();
        await using var db = fixture.CreateContext(tenant);

        var made = await WhatsAppCustomers.FindOrMakeAsync(db, "Yeni Biri", "+905330000000", CancellationToken.None);

        Assert.Equal(0, made.Id);
        Assert.Equal(EntityState.Added, db.Entry(made).State);
    }

    [RequiresDockerFact]
    public async Task Rename_MovesEveryWhatsAppOrder_AndLeavesWebOrders()
    {
        var tenant = FakeCurrentUser.ATenant();
        var id = await RecordAsync(
            tenant,
            "Ahmet ornek",
            "+905321112233",
            Order(1, "Ahmet ornek", "+905321112233", Now),
            Order(2, "Ahmet ornek", "+905321112233", Now.AddDays(1))
        );
        await using (var db = fixture.CreateContext(tenant))
        {
            db.TrackedOrders.Add(WebOrder(3, "Ahmet ornek", "+905321112233", TrackedOrderStatus.Delivered));
            await db.SaveChangesAsync();
        }

        await using (var db = fixture.CreateContext(tenant))
        {
            var customer = await db.WhatsAppCustomers.SingleAsync(c => c.Id == id);
            await WhatsAppCustomers.RenameAsync(
                db,
                customer,
                "Ahmet Örnek",
                "+905321112234",
                Now,
                CancellationToken.None
            );
            await db.SaveChangesAsync();
        }

        await using var read = fixture.CreateContext(tenant);
        var orders = await read.TrackedOrders.ToDictionaryAsync(o => o.Number);
        Assert.All(
            new[] { orders[1], orders[2] },
            o => Assert.Equal(("Ahmet Örnek", "+905321112234"), (o.CustomerName, o.Phone))
        );
        Assert.Equal("Ahmet ornek", orders[3].CustomerName);
        Assert.Equal(
            TrackedOrder.KeyOf("Ahmet Örnek", "+905321112234"),
            (await read.WhatsAppCustomers.SingleAsync()).Key
        );
    }

    [RequiresDockerFact]
    public async Task Merge_JoinsTheOrders_CountsThemAgain_AndRemovesTheEmptyRecord()
    {
        var tenant = FakeCurrentUser.ATenant();
        var mehmet = await RecordAsync(
            tenant,
            "Mehmet Yılmaz",
            "+905334445566",
            Order(1, "Mehmet Yılmaz", "+905334445566", Now)
        );
        var memet = await RecordAsync(
            tenant,
            "Memet Yilmaz",
            "+905334445567",
            Order(2, "Memet Yilmaz", "+905334445567", Now.AddDays(1)),
            Order(3, "Memet Yilmaz", "+905334445567", Now.AddDays(2))
        );

        await using (var db = fixture.CreateContext(tenant))
        {
            var from = await db.WhatsAppCustomers.SingleAsync(c => c.Id == memet);
            var into = await db.WhatsAppCustomers.SingleAsync(c => c.Id == mehmet);
            await WhatsAppCustomers.MergeAsync(db, from, into, Now, CancellationToken.None);
            await db.SaveChangesAsync();
        }

        await using var read = fixture.CreateContext(tenant);
        var orders = await read.TrackedOrders.OrderBy(o => o.Number).ToListAsync();
        Assert.All(orders, o => Assert.Equal(mehmet, o.CustomerId));
        Assert.All(orders, o => Assert.Equal("Mehmet Yılmaz", o.CustomerName));
        Assert.Equal([1, 2, 3], orders.Select(o => o.CustomerOrderCount));
        Assert.Equal(mehmet, (await read.WhatsAppCustomers.SingleAsync()).Id);
    }

    /// <summary>A return is a return whichever way the order came: the record's WhatsApp orders, and web orders by key.</summary>
    [RequiresDockerFact]
    public async Task ReturnsAsync_CountsWhatsAppByRecord_AndWebByKey()
    {
        var tenant = FakeCurrentUser.ATenant();
        var returned = Order(1, "Halil Çetintaş", "+905321112233", Now);
        returned.RecordShipment(new OrderShipment("DHL", "1", null, Now, null, Now.AddDays(3)), Now);
        var id = await RecordAsync(tenant, "Halil Çetintaş", "+905321112233", returned);
        await using (var db = fixture.CreateContext(tenant))
        {
            db.TrackedOrders.Add(WebOrder(2, "HALİL ÇETİNTAŞ", "+905321112233", TrackedOrderStatus.Returned));
            db.TrackedOrders.Add(WebOrder(3, "Başka Biri", "+905321112233", TrackedOrderStatus.Returned));
            await db.SaveChangesAsync();
        }

        await using var read = fixture.CreateContext(tenant);
        var customer = await read.WhatsAppCustomers.SingleAsync(c => c.Id == id);
        Assert.Equal(
            2,
            await CustomerHistory.ReturnsAsync(read, customer.Id, customer.Key, null, CancellationToken.None)
        );
    }

    /// <summary>Two tabs typing the first order of the same new customer at once: one record, both orders on it.</summary>
    [RequiresDockerFact]
    public async Task Save_ARaceForTheSameNewCustomer_EndsInOneRecord()
    {
        var tenant = FakeCurrentUser.ATenant();
        await using var first = fixture.CreateContext(tenant);
        await using var second = fixture.CreateContext(tenant);
        var a = await WhatsAppCustomers.FindOrMakeAsync(first, "Yeni Biri", "+905330000000", CancellationToken.None);
        var b = await WhatsAppCustomers.FindOrMakeAsync(second, "Yeni Biri", "+905330000000", CancellationToken.None);
        var one = Order(1, "Yeni Biri", "+905330000000", Now);
        var two = Order(2, "Yeni Biri", "+905330000000", Now);
        one.BelongTo(a);
        two.BelongTo(b);
        first.TrackedOrders.Add(one);
        second.TrackedOrders.Add(two);

        await WhatsAppCustomers.SaveAsync(first, CancellationToken.None);
        await WhatsAppCustomers.SaveAsync(second, CancellationToken.None);

        await using var read = fixture.CreateContext(tenant);
        var customer = await read.WhatsAppCustomers.SingleAsync();
        Assert.All(await read.TrackedOrders.ToListAsync(), o => Assert.Equal(customer.Id, o.CustomerId));
    }
}
