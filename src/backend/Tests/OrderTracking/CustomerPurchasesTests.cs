using System.Globalization;
using System.Threading.Channels;
using KuyumSmart.Application.Common.Interfaces.OrderTracking;
using KuyumSmart.Application.OrderTracking.Common;
using KuyumSmart.Application.OrderTracking.Customers.GetCustomerHistory;
using KuyumSmart.Application.OrderTracking.Customers.GetOrderCustomers;
using KuyumSmart.Application.OrderTracking.Orders.CancelTrackedOrder;
using KuyumSmart.Application.OrderTracking.Orders.CreateTrackedOrder;
using KuyumSmart.Application.OrderTracking.Orders.GetTrackedOrder;
using KuyumSmart.Application.OrderTracking.Orders.ResendTrackedOrder;
using KuyumSmart.Application.OrderTracking.Orders.UpdateTrackedOrder;
using KuyumSmart.Domain.OrderTracking;
using KuyumSmart.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;

namespace KuyumSmart.Tests.OrderTracking;

/// <summary>
/// A customer's purchases are every order of theirs that was not cancelled — web or WhatsApp, a resend after a return
/// included, a repair not — found by the one key the orders share. "İki sipariş verdi: bir teslim, bir iade."
/// </summary>
[Collection(SqlServerCollection.Name)]
public class CustomerPurchasesTests(SqlServerFixture fixture)
{
    private static readonly DateTimeOffset Now = new(2026, 10, 22, 9, 0, 0, TimeSpan.Zero);

    private const string Name = "Ayşe Yılmaz";
    private const string Phone = "+905320001122";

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

    /// <summary>An order typed from a WhatsApp chat, as the form saves it.</summary>
    private async Task<int> TypeAsync(FakeCurrentUser tenant, DateTimeOffset? orderedAt = null, int? repairOf = null)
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
                RepairOf = repairOf,
                CustomerName = Name,
                Phone = Phone,
                City = "İstanbul",
                District = "Avcılar",
                AddressLine = "Merkez mah.",
                Note = repairOf is null ? null : "Kilidi kırık",
                Lines = [new TrackedOrderLineRequest(null, product.Id, 1, repairOf is null ? 1000m : 0m, null, null, false)],
            },
            CancellationToken.None
        );
        Assert.True(created.IsSuccess, created.IsFailure ? created.Error.Code : null);
        return created.Value;
    }

    private async Task<int> WebAsync(
        FakeCurrentUser tenant,
        int number,
        TrackedOrderStatus status = TrackedOrderStatus.Open,
        DateTimeOffset? placed = null,
        string? name = null,
        string? phone = null
    )
    {
        await using var db = fixture.CreateContext(tenant);
        var order = TrackedOrder.Import(
            number,
            new ChannelOrder(
                "ikas-" + number,
                number.ToString(CultureInfo.InvariantCulture),
                placed ?? Now,
                new OrderCustomer(name ?? Name.ToUpperInvariant(), phone ?? Phone, "İstanbul", "Avcılar", "Merkez mah."),
                [
                    new OrderLineDraft(
                        null,
                        "p-1",
                        "Harf Kolye",
                        null,
                        1,
                        1000m,
                        new LineAttributes("A Y"),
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
                new OrderShipment(null, null, null, null, null),
                null,
                null
            ),
            Now
        );
        db.TrackedOrders.Add(order);
        await db.SaveChangesAsync();
        return order.Id;
    }

    private async Task ReturnedAsync(FakeCurrentUser tenant, int orderId)
    {
        await using var db = fixture.CreateContext(tenant);
        var order = await db.TrackedOrders.SingleAsync(o => o.Id == orderId);
        Assert.True(
            order.RecordShipment(new OrderShipment("DHL", "1", null, Now, null, Now.AddDays(3)), Now).IsSuccess
        );
        await db.SaveChangesAsync();
    }

    private async Task<int> ResendAsync(FakeCurrentUser tenant, int sourceId)
    {
        await using var write = fixture.CreateContext(tenant);
        var made = await new ResendTrackedOrderCommandHandler(write, tenant, new Bus(), new FixedTimeProvider(Now)).Handle(
            new ResendTrackedOrderCommand(sourceId),
            CancellationToken.None
        );
        Assert.True(made.IsSuccess, made.IsFailure ? made.Error.Code : null);
        return made.Value;
    }

    private async Task CancelAsync(FakeCurrentUser tenant, int orderId)
    {
        await using var write = fixture.CreateContext(tenant);
        var cancelled = await new CancelTrackedOrderCommandHandler(
            write,
            new FakeLocalizer(),
            new FixedTimeProvider(Now)
        ).Handle(new CancelTrackedOrderCommand(orderId, "Müşteri vazgeçti"), CancellationToken.None);
        Assert.True(cancelled.IsSuccess);
    }

    /// <summary>The order as it is, set right on another name and phone — a typed order or a web one, as the form saves it.</summary>
    private async Task EditCustomerAsync(FakeCurrentUser tenant, int orderId, string name, string phone)
    {
        await using var write = fixture.CreateContext(tenant);
        var order = await write.TrackedOrders.AsNoTracking().Include(o => o.Lines).SingleAsync(o => o.Id == orderId);
        var edited = await new UpdateTrackedOrderCommandHandler(
            write,
            new FakeLocalizer(),
            new FixedTimeProvider(Now.AddHours(1))
        ).Handle(
            new UpdateTrackedOrderCommand
            {
                Id = orderId,
                CustomerName = name,
                Phone = phone,
                City = order.City,
                District = order.District,
                AddressLine = order.AddressLine,
                PaymentMethod = order.PaymentMethod,
                PaymentStatus = order.PaymentStatus,
                PaymentNote = await write.PaymentNoteWordsAsync(order.PaymentNoteId),
                ShippingFee = order.ShippingFee,
                GiftNote = order.GiftNote,
                Note = order.Note,
                SpecialShipDate = order.SpecialShipDate,
                IsUrgent = order.IsUrgent,
                Lines =
                [
                    .. order.Lines.Select(l => new TrackedOrderLineRequest(
                        l.Id,
                        l.CatalogProductId,
                        l.Quantity,
                        l.UnitPrice,
                        null,
                        null,
                        false
                    )),
                ],
            },
            CancellationToken.None
        );
        Assert.True(edited.IsSuccess, edited.IsFailure ? edited.Error.Code : null);
    }

    private async Task<OrderCustomerDto> CustomerAsync(FakeCurrentUser tenant)
    {
        await using var read = fixture.CreateContext(tenant);
        var page = await new GetOrderCustomersQueryHandler(read).Handle(
            new GetOrderCustomersQuery(),
            CancellationToken.None
        );
        return Assert.Single(page.Value.Items);
    }

    private async Task<int> TagOfAsync(FakeCurrentUser tenant, int orderId)
    {
        await using var read = fixture.CreateContext(tenant);
        return (await read.TrackedOrders.SingleAsync(o => o.Id == orderId)).CustomerOrderCount;
    }

    /// <summary>The 31 October case: a web order came back, was sent again from the panel, and was taken.</summary>
    [RequiresDockerFact]
    public async Task AResend_AfterAWebReturn_MakesTheCustomerTwoOrdersAndOneReturn()
    {
        var tenant = await TenantAsync();
        var web = await WebAsync(tenant, 501, TrackedOrderStatus.Returned);

        var resend = await ResendAsync(tenant, web);

        var customer = await CustomerAsync(tenant);
        Assert.Equal((2, 1), (customer.OrderCount, customer.ReturnCount));
        Assert.Equal(2, await TagOfAsync(tenant, resend));
    }

    [RequiresDockerFact]
    public async Task AResend_AfterATypedReturn_IsTheCustomersSecondOrder()
    {
        var tenant = await TenantAsync();
        var first = await TypeAsync(tenant, Now.AddDays(-5));
        await ReturnedAsync(tenant, first);

        var resend = await ResendAsync(tenant, first);

        var customer = await CustomerAsync(tenant);
        Assert.Equal((2, 1, 2), (customer.OrderCount, customer.ReturnCount, customer.AllOrders));
        Assert.Equal((1, 2), (await TagOfAsync(tenant, first), await TagOfAsync(tenant, resend)));
    }

    /// <summary>A repair is free and the same piece again: it is no order the customer placed.</summary>
    [RequiresDockerFact]
    public async Task ARepair_IsNoPurchase()
    {
        var tenant = await TenantAsync();
        var first = await TypeAsync(tenant, Now.AddDays(-5));
        await using (var db = fixture.CreateContext(tenant))
        {
            var order = await db.TrackedOrders.SingleAsync(o => o.Id == first);
            Assert.True(order.RecordShipment(new OrderShipment("DHL", "1", null, Now, Now.AddDays(2)), Now).IsSuccess);
            await db.SaveChangesAsync();
        }

        var repair = await TypeAsync(tenant, repairOf: first);

        Assert.Equal(1, (await CustomerAsync(tenant)).OrderCount);
        Assert.Equal(1, await TagOfAsync(tenant, repair));
    }

    /// <summary>The web shop's order and the typed one are one customer's: the second order is the second, whichever channel.</summary>
    [RequiresDockerFact]
    public async Task AWebOrder_CountsAmongAWhatsAppCustomersOrders()
    {
        var tenant = await TenantAsync();
        await WebAsync(tenant, 501, placed: Now.AddDays(-3));

        var typed = await TypeAsync(tenant);

        Assert.Equal(2, (await CustomerAsync(tenant)).OrderCount);
        Assert.Equal(2, await TagOfAsync(tenant, typed));
    }

    /// <summary>A web order cancelled in the panel was no purchase: the typed order after it is the customer's first.</summary>
    [RequiresDockerFact]
    public async Task ACancelledWebOrder_CountsNoOneAfterIt()
    {
        var tenant = await TenantAsync();
        var web = await WebAsync(tenant, 501, placed: Now.AddDays(-3));
        var typed = await TypeAsync(tenant);
        Assert.Equal(2, await TagOfAsync(tenant, typed));

        await CancelAsync(tenant, web);

        Assert.Equal(1, await TagOfAsync(tenant, typed));
        Assert.Equal(1, (await CustomerAsync(tenant)).OrderCount);
    }

    /// <summary>A web order the tenant sets right on someone else was never this customer's: the typed order is their first.</summary>
    [RequiresDockerFact]
    public async Task AWebOrder_SetRightOnAnotherCustomer_IsNoLongerCounted()
    {
        var tenant = await TenantAsync();
        var web = await WebAsync(tenant, 501, placed: Now.AddDays(-3));
        var typed = await TypeAsync(tenant);
        Assert.Equal(2, await TagOfAsync(tenant, typed));

        await EditCustomerAsync(tenant, web, "Başka Biri", "05320009999");

        Assert.Equal(1, await TagOfAsync(tenant, typed));
    }

    /// <summary>
    /// A customer set right on the name their web order was placed under is one person with it: the key is theirs, and
    /// the web order is counted among their purchases.
    /// </summary>
    [RequiresDockerFact]
    public async Task ACustomerSetRight_TakesInTheWebOrdersOfTheirNewKey()
    {
        var tenant = await TenantAsync();
        await WebAsync(tenant, 501, placed: Now.AddDays(-3), name: "Ayşe Yılmaz Kaya");
        var typed = await TypeAsync(tenant);
        Assert.Equal(1, await TagOfAsync(tenant, typed));

        await EditCustomerAsync(tenant, typed, "Ayşe Yılmaz Kaya", Phone);

        Assert.Equal(2, await TagOfAsync(tenant, typed));
        Assert.Equal(2, (await CustomerAsync(tenant)).OrderCount);
    }

    /// <summary>
    /// A name alone is no one: two web orders of one name and no phone may be two people, so neither is counted among the
    /// other's orders or returns — Ünal Bey's rule is the phone and the name.
    /// </summary>
    [RequiresDockerFact]
    public async Task AWebOrderWithNoPhone_IsNotCountedWithAnotherOfTheSameName()
    {
        var tenant = await TenantAsync();
        var open = await WebAsync(tenant, 501, phone: "");
        await WebAsync(tenant, 502, TrackedOrderStatus.Returned, phone: "");

        await using var read = fixture.CreateContext(tenant);
        var detail = (
            await new GetTrackedOrderQueryHandler(read, tenant, new FixedTimeProvider(Now)).Handle(
                new GetTrackedOrderQuery(open),
                CancellationToken.None
            )
        ).Value;

        Assert.Equal((0, 0), (detail.CustomerSales, detail.CustomerReturnCount));
    }

    /// <summary>The entry form's warning reads the same figure: a web order that came back is an order of the customer's.</summary>
    [RequiresDockerFact]
    public async Task TheEntryFormsLookup_CountsAWebOrderAsAPurchase()
    {
        var tenant = await TenantAsync();
        await WebAsync(tenant, 501, TrackedOrderStatus.Returned);

        await using var read = fixture.CreateContext(tenant);
        var history = (
            await new GetCustomerHistoryQueryHandler(read).Handle(
                new GetCustomerHistoryQuery("ayşe yılmaz", "0532 000 11 22"),
                CancellationToken.None
            )
        ).Value;

        Assert.Equal((1, 1), (history.OrderCount, history.ReturnCount));
    }
}
