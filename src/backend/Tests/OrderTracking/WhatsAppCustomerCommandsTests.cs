using System.Threading.Channels;
using FluentValidation.TestHelper;
using KuyumSmart.Application.Common.Interfaces.OrderTracking;
using KuyumSmart.Application.OrderTracking.Common;
using KuyumSmart.Application.OrderTracking.Customers.AddCustomer;
using KuyumSmart.Application.OrderTracking.Customers.DeleteCustomer;
using KuyumSmart.Application.OrderTracking.Customers.GetCustomer;
using KuyumSmart.Application.OrderTracking.Customers.GetOrderCustomers;
using KuyumSmart.Application.OrderTracking.Customers.UpdateCustomer;
using KuyumSmart.Application.OrderTracking.Orders.CreateTrackedOrder;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.OrderTracking;
using KuyumSmart.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;

namespace KuyumSmart.Tests.OrderTracking;

/// <summary>
/// "WhatsApp müşterileri": a customer added without an order, edited in one place — their orders follow — two records
/// of one person merged on the shop's word, and a record opened by mistake deleted while it has no order.
/// </summary>
[Collection(SqlServerCollection.Name)]
public class WhatsAppCustomerCommandsTests(SqlServerFixture fixture)
{
    private static readonly DateTimeOffset Now = new(2026, 10, 24, 9, 0, 0, TimeSpan.Zero);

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

    private async Task<int> EnterAsync(FakeCurrentUser shop, string name, string phone, DateTimeOffset at)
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
                OrderedAt = at,
                CustomerName = name,
                Phone = phone,
                City = "Kocaeli",
                District = "Derince",
                AddressLine = "Sipariş kapısı",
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

    private async Task<Result<int>> AddAsync(FakeCurrentUser shop, string name, string phone, string? city = null)
    {
        await using var write = fixture.CreateContext(shop);
        return await new AddWhatsAppCustomerCommandHandler(write, new FixedTimeProvider(Now)).Handle(
            new AddWhatsAppCustomerCommand
            {
                CustomerName = name,
                Phone = phone,
                City = city,
                District = city is null ? null : "Avcılar",
                AddressLine = city is null ? null : "Dialog kapısı",
            },
            CancellationToken.None
        );
    }

    private async Task<Result> UpdateAsync(
        FakeCurrentUser shop,
        int id,
        string name,
        string phone,
        bool merge = false,
        string? addressLine = null,
        string? note = null
    )
    {
        await using var write = fixture.CreateContext(shop);
        var saved = await write.WhatsAppCustomers.AsNoTracking().SingleAsync(c => c.Id == id);
        return await new UpdateWhatsAppCustomerCommandHandler(write, new FixedTimeProvider(Now.AddHours(1))).Handle(
            new UpdateWhatsAppCustomerCommand
            {
                Id = id,
                CustomerName = name,
                Phone = phone,
                City = saved.City,
                District = saved.District,
                AddressLine = addressLine ?? saved.AddressLine,
                Note = note ?? saved.Note,
                Merge = merge,
            },
            CancellationToken.None
        );
    }

    private async Task<int> CustomerOfAsync(FakeCurrentUser shop, int orderId)
    {
        await using var read = fixture.CreateContext(shop);
        return (await read.TrackedOrders.SingleAsync(o => o.Id == orderId)).CustomerId!.Value;
    }

    [RequiresDockerFact]
    public async Task Add_WithoutAnAddress_IsACustomerWithNoOrder()
    {
        var shop = await ShopAsync();

        var added = await AddAsync(shop, "Ayşe Yılmaz", "0532 000 11 22");

        await using var read = fixture.CreateContext(shop);
        var page = await new GetOrderCustomersQueryHandler(read).Handle(
            new GetOrderCustomersQuery(),
            CancellationToken.None
        );
        var row = Assert.Single(page.Value.Items);
        Assert.Equal(added.Value, row.Id);
        Assert.Equal(
            ("Ayşe Yılmaz", "+905320001122", 0, (DateTimeOffset?)null),
            (row.Name, row.Phone, row.AllOrders, row.LastOrderedAt)
        );
    }

    [RequiresDockerFact]
    public async Task Add_RefusesAKnownCustomer()
    {
        var shop = await ShopAsync();
        await AddAsync(shop, "Ayşe Yılmaz", "0532 000 11 22");

        var again = await AddAsync(shop, "AYŞE  YILMAZ", "+905320001122");

        Assert.Equal(OrderTrackingErrors.CustomerExists, again.Error);
    }

    [RequiresDockerFact]
    public async Task Update_SpellingFix_FollowsOnOrders_EachKeepingItsAddress()
    {
        var shop = await ShopAsync();
        var order = await EnterAsync(shop, "Ahmet ornek", "0532 111 22 33", Now);
        var id = await CustomerOfAsync(shop, order);

        Assert.True((await UpdateAsync(shop, id, "Ahmet Örnek", "0532 111 22 33")).IsSuccess);

        await using var read = fixture.CreateContext(shop);
        var saved = await read.TrackedOrders.SingleAsync(o => o.Id == order);
        Assert.Equal(("Ahmet Örnek", "Sipariş kapısı"), (saved.CustomerName, saved.AddressLine));
    }

    [RequiresDockerFact]
    public async Task Update_ToAnotherCustomer_AsksFirst()
    {
        var shop = await ShopAsync();
        var mehmet = await AddAsync(shop, "Mehmet Yılmaz", "0533 444 55 66");
        var memet = await AddAsync(shop, "Memet Yilmaz", "0533 444 55 67");

        var result = await UpdateAsync(shop, memet.Value, "Mehmet Yılmaz", "0533 444 55 66");

        Assert.Equal(OrderTrackingErrors.CustomerExists, result.Error);
        await using var read = fixture.CreateContext(shop);
        Assert.Equal(2, await read.WhatsAppCustomers.CountAsync());
        Assert.True(mehmet.IsSuccess);
    }

    [RequiresDockerFact]
    public async Task Update_Merge_JoinsTheOrders_AndCountsThemAgain()
    {
        var shop = await ShopAsync();
        var first = await EnterAsync(shop, "Mehmet Yılmaz", "0533 444 55 66", Now);
        var second = await EnterAsync(shop, "Memet Yilmaz", "0533 444 55 67", Now.AddDays(1));
        var mehmet = await CustomerOfAsync(shop, first);
        var memet = await CustomerOfAsync(shop, second);

        Assert.True((await UpdateAsync(shop, memet, "Mehmet Yılmaz", "0533 444 55 66", merge: true)).IsSuccess);

        await using var read = fixture.CreateContext(shop);
        Assert.Equal(mehmet, (await read.WhatsAppCustomers.SingleAsync()).Id);
        var orders = await read.TrackedOrders.OrderBy(o => o.OrderedAt).ToListAsync();
        Assert.All(orders, o => Assert.Equal(mehmet, o.CustomerId));
        Assert.Equal([1, 2], orders.Select(o => o.CustomerOrderCount));
    }

    /// <summary>The address is the record's own: a shipped parcel went where it went.</summary>
    [RequiresDockerFact]
    public async Task Update_Address_LeavesOrdersAlone()
    {
        var shop = await ShopAsync();
        var order = await EnterAsync(shop, "Ahmet Örnek", "0532 111 22 33", Now);
        var id = await CustomerOfAsync(shop, order);

        Assert.True((await UpdateAsync(shop, id, "Ahmet Örnek", "0532 111 22 33", addressLine: "Yeni kapı")).IsSuccess);

        await using var read = fixture.CreateContext(shop);
        Assert.Equal("Yeni kapı", (await read.WhatsAppCustomers.SingleAsync()).AddressLine);
        Assert.Equal("Sipariş kapısı", (await read.TrackedOrders.SingleAsync()).AddressLine);
    }

    [RequiresDockerFact]
    public async Task Delete_RefusesACustomerWithACancelledOrder()
    {
        var shop = await ShopAsync();
        var order = await EnterAsync(shop, "Ahmet Örnek", "0532 111 22 33", Now);
        await using (var db = fixture.CreateContext(shop))
        {
            (await db.TrackedOrders.SingleAsync()).Cancel(Now);
            await db.SaveChangesAsync();
        }
        var id = await CustomerOfAsync(shop, order);

        await using var write = fixture.CreateContext(shop);
        var result = await new DeleteWhatsAppCustomerCommandHandler(write).Handle(
            new DeleteWhatsAppCustomerCommand(id),
            CancellationToken.None
        );

        Assert.Equal(OrderTrackingErrors.CustomerHasOrders, result.Error);
    }

    [RequiresDockerFact]
    public async Task Delete_RemovesAnEmptyRecord()
    {
        var shop = await ShopAsync();
        var added = await AddAsync(shop, "Yanlış Kayıt", "0532 999 88 77");

        await using (var write = fixture.CreateContext(shop))
        {
            var result = await new DeleteWhatsAppCustomerCommandHandler(write).Handle(
                new DeleteWhatsAppCustomerCommand(added.Value),
                CancellationToken.None
            );
            Assert.True(result.IsSuccess);
        }

        await using var read = fixture.CreateContext(shop);
        Assert.False(await read.WhatsAppCustomers.AnyAsync());
    }

    [RequiresDockerFact]
    public async Task Get_IsTheDialogsCustomer_AndTheListFindsOneByNameAndPhone()
    {
        var shop = await ShopAsync();
        var added = await AddAsync(shop, "Ayşe Yılmaz", "0532 000 11 22", "İstanbul");
        await AddAsync(shop, "Başka Biri", "0532 000 11 23");

        await using var read = fixture.CreateContext(shop);
        var one = await new GetWhatsAppCustomerQueryHandler(read).Handle(
            new GetWhatsAppCustomerQuery(added.Value),
            CancellationToken.None
        );
        Assert.Equal(
            ("Ayşe Yılmaz", "İstanbul", "Avcılar", "Dialog kapısı"),
            (one.Value.CustomerName, one.Value.City, one.Value.District, one.Value.AddressLine)
        );

        var byKey = await new GetOrderCustomersQueryHandler(read).Handle(
            new GetOrderCustomersQuery { Name = "ayşe yılmaz", Phone = "05320001122" },
            CancellationToken.None
        );
        Assert.Equal(added.Value, Assert.Single(byKey.Value.Items).Id);
    }

    /// <summary>"Müşterileri il ilçeye göre filtrele": the record's last address.</summary>
    [RequiresDockerFact]
    public async Task List_FiltersByCityAndDistrict()
    {
        var shop = await ShopAsync();
        await EnterAsync(shop, "Kocaelili", "0532 111 22 33", Now);
        await AddAsync(shop, "İstanbullu", "0532 111 22 34", "İstanbul");
        await AddAsync(shop, "Adressiz", "0532 111 22 35");

        await using var read = fixture.CreateContext(shop);
        var handler = new GetOrderCustomersQueryHandler(read);
        var kocaeli = await handler.Handle(new GetOrderCustomersQuery { City = "Kocaeli" }, CancellationToken.None);
        var avcilar = await handler.Handle(
            new GetOrderCustomersQuery { City = "İstanbul", District = "Avcılar" },
            CancellationToken.None
        );

        Assert.Equal("Kocaelili", Assert.Single(kocaeli.Value.Items).Name);
        Assert.Equal("İstanbullu", Assert.Single(avcilar.Value.Items).Name);
    }

    /// <summary>"Sipariş, iade ve tarihe göre sort": the columns the page sorts by.</summary>
    [RequiresDockerFact]
    public async Task List_SortsByOrders_Returns_AndLastOrder()
    {
        var shop = await ShopAsync();
        var returned = await EnterAsync(shop, "Çok Alan", "0532 111 22 33", Now);
        await EnterAsync(shop, "Çok Alan", "0532 111 22 33", Now.AddDays(1));
        await EnterAsync(shop, "Son Alan", "0532 111 22 34", Now.AddDays(2));
        await using (var db = fixture.CreateContext(shop))
        {
            (await db.TrackedOrders.SingleAsync(o => o.Id == returned)).RecordShipment(
                new OrderShipment("DHL", "1", null, Now, null, Now.AddDays(3)),
                Now
            );
            await db.SaveChangesAsync();
        }

        await using var read = fixture.CreateContext(shop);
        async Task<string[]> NamesAsync(string orderBy) =>
            [
                .. (
                    await new GetOrderCustomersQueryHandler(read).Handle(
                        new GetOrderCustomersQuery { OrderBy = orderBy },
                        CancellationToken.None
                    )
                ).Value.Items.Select(c => c.Name),
            ];

        Assert.Equal(["Çok Alan", "Son Alan"], await NamesAsync("orderCount desc"));
        Assert.Equal(["Son Alan", "Çok Alan"], await NamesAsync("orderCount"));
        Assert.Equal(["Çok Alan", "Son Alan"], await NamesAsync("returnCount desc"));
        Assert.Equal(["Son Alan", "Çok Alan"], await NamesAsync("lastOrderedAt desc"));
        Assert.Equal(["Çok Alan", "Son Alan"], await NamesAsync("lastOrderedAt"));
    }

    /// <summary>"Kapıda ödeme istemez, havale ister": the shop's note on the customer, read with their counts.</summary>
    [RequiresDockerFact]
    public async Task Update_KeepsTheNote_AndGetShowsItWithTheCounts()
    {
        var shop = await ShopAsync();
        var order = await EnterAsync(shop, "Ahmet Örnek", "0532 111 22 33", Now);
        var id = await CustomerOfAsync(shop, order);

        Assert.True((await UpdateAsync(shop, id, "Ahmet Örnek", "0532 111 22 33", note: "Havale ister")).IsSuccess);

        await using var read = fixture.CreateContext(shop);
        var one = (
            await new GetWhatsAppCustomerQueryHandler(read).Handle(
                new GetWhatsAppCustomerQuery(id),
                CancellationToken.None
            )
        ).Value;
        Assert.Equal("Havale ister", one.Note);
        Assert.Equal((1, 0, 1), (one.OrderCount, one.ReturnCount, one.AllOrders));
        Assert.Equal((await read.TrackedOrders.SingleAsync()).CustomerKey, one.Key);
    }

    /// <summary>Two records of one person merged: what the shop wrote on either stays.</summary>
    [RequiresDockerFact]
    public async Task Update_Merge_JoinsTheNotes()
    {
        var shop = await ShopAsync();
        var mehmet = await AddAsync(shop, "Mehmet Yılmaz", "0533 444 55 66");
        var memet = await AddAsync(shop, "Memet Yilmaz", "0533 444 55 67");
        await UpdateAsync(shop, mehmet.Value, "Mehmet Yılmaz", "0533 444 55 66", note: "Havale ister");

        Assert.True(
            (
                await UpdateAsync(
                    shop,
                    memet.Value,
                    "Mehmet Yılmaz",
                    "0533 444 55 66",
                    merge: true,
                    note: "Yüzük ölçüsü 14"
                )
            ).IsSuccess
        );

        await using var read = fixture.CreateContext(shop);
        Assert.Equal("Havale ister\nYüzük ölçüsü 14", (await read.WhatsAppCustomers.SingleAsync()).Note);
    }

    /// <summary>Two notes that do not fit together are never cut: the merge waits for the shop to shorten one.</summary>
    [RequiresDockerFact]
    public async Task Update_Merge_NotesTooLongTogether_IsRefused_AndNothingMoves()
    {
        var shop = await ShopAsync();
        var mehmet = await AddAsync(shop, "Mehmet Yılmaz", "0533 444 55 66");
        var memet = await AddAsync(shop, "Memet Yilmaz", "0533 444 55 67");
        await UpdateAsync(shop, mehmet.Value, "Mehmet Yılmaz", "0533 444 55 66", note: new string('a', 1500));

        var merged = await UpdateAsync(
            shop,
            memet.Value,
            "Mehmet Yılmaz",
            "0533 444 55 66",
            merge: true,
            note: new string('b', 1500)
        );

        Assert.Equal(OrderTrackingErrors.NotesTooLongToMerge, merged.Error);
        await using var read = fixture.CreateContext(shop);
        Assert.Equal(2, await read.WhatsAppCustomers.CountAsync());
        Assert.Equal(1500, (await read.WhatsAppCustomers.SingleAsync(c => c.Id == mehmet.Value)).Note!.Length);
    }

    /// <summary>No customer is recorded without a number — the table refuses one whatever path wrote it.</summary>
    [RequiresDockerFact]
    public async Task ARecordWithoutAPhone_IsRefusedByTheTable()
    {
        var shop = await ShopAsync();
        await using var db = fixture.CreateContext(shop);
        db.WhatsAppCustomers.Add(WhatsAppCustomer.Create("Nilgün Kalkan", ""));
        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
    }
}

/// <summary>What a customer record must be: a name, a phone the order form takes, and a place that exists — if given.</summary>
public class WhatsAppCustomerValidationTests
{
    private static readonly AddWhatsAppCustomerCommandValidator Validator = new(new FakeLocalizer());

    [Fact]
    public void ANameAndAPhone_AreEnough() =>
        Validator
            .TestValidate(new AddWhatsAppCustomerCommand { CustomerName = "Ayşe", Phone = "0532 000 11 22" })
            .ShouldNotHaveAnyValidationErrors();

    [Fact]
    public void AnEmptyName_IsRefused() =>
        Validator
            .TestValidate(new AddWhatsAppCustomerCommand { CustomerName = " ", Phone = "0532 000 11 22" })
            .ShouldHaveValidationErrorFor(c => c.CustomerName);

    [Fact]
    public void AShortPhone_IsRefused() =>
        Validator
            .TestValidate(new AddWhatsAppCustomerCommand { CustomerName = "Ayşe", Phone = "532 000 11" })
            .ShouldHaveValidationErrorFor(c => c.Phone);

    [Theory]
    [InlineData("53546112181", false)]
    [InlineData("+44 7911 123456", true)]
    public void APhone_IsTheOrderFormsRule(string phone, bool taken)
    {
        var result = Validator.TestValidate(new AddWhatsAppCustomerCommand { CustomerName = "Ayşe", Phone = phone });
        if (taken)
            result.ShouldNotHaveValidationErrorFor(c => c.Phone);
        else
            result.ShouldHaveValidationErrorFor(c => c.Phone);
    }

    [Fact]
    public void ANoteTooLong_IsRefused() =>
        Validator
            .TestValidate(
                new AddWhatsAppCustomerCommand
                {
                    CustomerName = "Ayşe",
                    Phone = "0532 000 11 22",
                    Note = new string('a', 2001),
                }
            )
            .ShouldHaveValidationErrorFor(c => c.Note);

    [Fact]
    public void ADistrictWithoutACity_IsRefused() =>
        Validator
            .TestValidate(
                new AddWhatsAppCustomerCommand
                {
                    CustomerName = "Ayşe",
                    Phone = "0532 000 11 22",
                    District = "Avcılar",
                }
            )
            .ShouldHaveValidationErrorFor(c => c.City);

    [Fact]
    public void ADistrictOfAnotherCity_IsRefused() =>
        Validator
            .TestValidate(
                new AddWhatsAppCustomerCommand
                {
                    CustomerName = "Ayşe",
                    Phone = "0532 000 11 22",
                    City = "Ankara",
                    District = "Avcılar",
                }
            )
            .ShouldHaveValidationErrorFor(c => c.District);
}
