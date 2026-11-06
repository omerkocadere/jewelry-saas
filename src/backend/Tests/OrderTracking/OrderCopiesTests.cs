using KuyumSmart.Application.OrderTracking.Common;
using KuyumSmart.Application.OrderTracking.Orders.CreateTrackedOrder;
using KuyumSmart.Application.OrderTracking.Orders.GetTrackedOrder;
using KuyumSmart.Application.OrderTracking.Orders.ResendTrackedOrder;
using KuyumSmart.Application.OrderTracking.Orders.UpdateTrackedOrder;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.OrderTracking;
using KuyumSmart.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;

namespace KuyumSmart.Tests.OrderTracking;

/// <summary>
/// A resend after a return and a repair are new orders made from the one they follow — two parcels for the DHL matching
/// to tell apart. A returned order is sent again once; a repair needs a delivered piece.
/// </summary>
[Collection(SqlServerCollection.Name)]
public class OrderCopiesTests(SqlServerFixture fixture)
{
    private static readonly DateTimeOffset Now = new(2026, 10, 22, 9, 0, 0, TimeSpan.Zero);

    private sealed class Bus : KuyumSmart.Application.Common.Interfaces.OrderTracking.IOrderArrivalBus
    {
        public System.Threading.Channels.ChannelReader<OrderArrival> Subscribe(int tenantId) =>
            throw new NotSupportedException();

        public void Unsubscribe(int tenantId, System.Threading.Channels.ChannelReader<OrderArrival> reader) =>
            throw new NotSupportedException();

        public List<OrderArrival> Published { get; } = [];

        public void Publish(int tenantId, OrderArrival arrival) => Published.Add(arrival);
    }

    private static ResendTrackedOrderCommandHandler Resend(
        KuyumSmart.Application.Common.Interfaces.IApplicationDbContext context,
        FakeCurrentUser tenant,
        Bus? bus = null
    ) => new(context, tenant, bus ?? new Bus(), new FixedTimeProvider(Now));

    private static TrackedOrder Order(int number, int? productId) =>
        TrackedOrder
            .Enter(
                number,
                Now,
                new OrderCustomer("Ümran Altuğ", "+905321112233", "İstanbul", "Avcılar", "Merkez mah."),
                new OrderTerms(null, false, null, null),
                OrderPaymentMethod.CashOnDelivery,
                50m,
                null,
                [new OrderLineDraft(productId, null, "Harf Kolye", null, 1, 1000m, new LineAttributes("Ü A"))],
                1,
                Now
            )
            .Value;

    /// <summary>A tenant with one product and one order, the order brought to the given parcel state.</summary>
    private async Task<(FakeCurrentUser Tenant, int OrderId, int ProductId)> TenantAsync(
        Func<TrackedOrder, Result>? state
    )
    {
        var tenant = FakeCurrentUser.ATenant();
        await using var db = fixture.CreateContext(tenant);
        var product = OrderCatalogProduct.FromChannel("p-1");
        product.TakeChannel("Harf Kolye", null, 1000m, null, true, []);
        db.OrderCatalogProducts.Add(product);
        await db.SaveChangesAsync();
        // Outside the counter's range, so the numbers the handlers reserve never meet it.
        var order = Order(900, product.Id);
        if (state is not null)
            Assert.True(state(order).IsSuccess);
        db.TrackedOrders.Add(order);
        await db.SaveChangesAsync();
        return (tenant, order.Id, product.Id);
    }

    private static Result Returned(TrackedOrder o) =>
        o.RecordShipment(new OrderShipment("DHL", "1", null, Now, null, Now.AddDays(3)), Now);

    private static Result Delivered(TrackedOrder o) =>
        o.RecordShipment(new OrderShipment("DHL", "1", null, Now, Now.AddDays(2)), Now);

    [RequiresDockerFact]
    public async Task ASecondResend_IsRefused_AndTheDatabaseHoldsTheLine()
    {
        var (tenant, orderId, _) = await TenantAsync(Returned);

        await using (var write = fixture.CreateContext(tenant))
        {
            var first = await Resend(write, tenant)
                .Handle(new ResendTrackedOrderCommand(orderId), CancellationToken.None);
            Assert.True(first.IsSuccess);
        }

        await using (var write = fixture.CreateContext(tenant))
        {
            var second = await Resend(write, tenant)
                .Handle(new ResendTrackedOrderCommand(orderId), CancellationToken.None);
            Assert.Equal(OrderTrackingErrors.AlreadyResent, second.Error);
        }

        // Two tabs past the check at once: the filtered unique index refuses the second row.
        await using var race = fixture.CreateContext(tenant);
        var source = await race.TrackedOrders.Include(o => o.Lines).SingleAsync(o => o.Id == orderId);
        race.TrackedOrders.Add(TrackedOrder.ResendOf(source, 77, 1, Now).Value);
        await Assert.ThrowsAsync<DbUpdateException>(() => race.SaveChangesAsync());
    }

    [RequiresDockerFact]
    public async Task ARepair_NeedsADeliveredSource()
    {
        var (tenant, orderId, productId) = await TenantAsync(state: null);
        CreateTrackedOrderCommand Repair() =>
            new()
            {
                RepairOf = orderId,
                CustomerName = "Ümran Altuğ",
                Phone = "0532 111 22 33",
                City = "İstanbul",
                District = "Avcılar",
                AddressLine = "Merkez mah.",
                Note = "Kilidi kırık",
                Lines = [new TrackedOrderLineRequest(null, productId, 1, 0m, "Ü A", null, false)],
            };

        await using (var write = fixture.CreateContext(tenant))
        {
            var refused = await new CreateTrackedOrderCommandHandler(
                write,
                tenant,
                new Bus(),
                new FakeLocalizer(),
                new FixedTimeProvider(Now)
            ).Handle(Repair(), CancellationToken.None);
            Assert.Equal(OrderTrackingErrors.NotDelivered, refused.Error);
        }

        await using (var db = fixture.CreateContext(tenant))
        {
            var order = await db.TrackedOrders.SingleAsync(o => o.Id == orderId);
            Assert.True(Delivered(order).IsSuccess);
            await db.SaveChangesAsync();
        }

        await using var again = fixture.CreateContext(tenant);
        var made = await new CreateTrackedOrderCommandHandler(
            again,
            tenant,
            new Bus(),
            new FakeLocalizer(),
            new FixedTimeProvider(Now)
        ).Handle(Repair(), CancellationToken.None);
        Assert.True(made.IsSuccess);
        var repair = await again.TrackedOrders.SingleAsync(o => o.Id == made.Value);
        Assert.Equal(OrderKind.Repair, repair.Kind);
        Assert.Equal(orderId, repair.SourceOrderId);
    }

    /// <summary>An order not returned is refused before a number is taken: the tenant's numbers keep no gap.</summary>
    [RequiresDockerFact]
    public async Task AResendOfAnOrderNotReturned_TakesNoNumber()
    {
        var (tenant, orderId, _) = await TenantAsync(Delivered);

        await using (var write = fixture.CreateContext(tenant))
        {
            var result = await Resend(write, tenant)
                .Handle(new ResendTrackedOrderCommand(orderId), CancellationToken.None);
            Assert.Equal(OrderTrackingErrors.NotReturned, result.Error);
        }

        await using var read = fixture.CreateContext(tenant);
        Assert.False(await read.TrackedOrderCounters.AnyAsync(c => c.TenantId == tenant.TenantId));
    }

    /// <summary>Whether the drawer offers "İadeden yeniden sevk et" on the order.</summary>
    private async Task<bool> OffersResendAsync(FakeCurrentUser tenant, int orderId)
    {
        await using var read = fixture.CreateContext(tenant);
        var detail = await new GetTrackedOrderQueryHandler(read, tenant, new FixedTimeProvider(Now)).Handle(
            new GetTrackedOrderQuery(orderId),
            CancellationToken.None
        );
        return detail.Value.CanResend;
    }

    /// <summary>A resend made by mistake and cancelled leaves the returned order free to be sent again.</summary>
    [RequiresDockerFact]
    public async Task ACancelledResend_FreesItsSource()
    {
        var (tenant, orderId, _) = await TenantAsync(Returned);
        Assert.True(await OffersResendAsync(tenant, orderId));
        int first;
        await using (var write = fixture.CreateContext(tenant))
        {
            first = (
                await Resend(write, tenant).Handle(new ResendTrackedOrderCommand(orderId), CancellationToken.None)
            ).Value;
        }
        Assert.False(await OffersResendAsync(tenant, orderId));
        var reason = await fixture.CancelReasonAsync(tenant);
        await using (var db = fixture.CreateContext(tenant))
        {
            var resend = await db.TrackedOrders.SingleAsync(o => o.Id == first);
            Assert.True(resend.Cancel(Now, reason).IsSuccess);
            await db.SaveChangesAsync();
        }
        Assert.True(await OffersResendAsync(tenant, orderId));

        await using var again = fixture.CreateContext(tenant);
        var second = await Resend(again, tenant).Handle(new ResendTrackedOrderCommand(orderId), CancellationToken.None);

        Assert.True(second.IsSuccess);
    }

    /// <summary>A resend is a new order on the panel, as one typed in the form: the colleagues' lists ask again.</summary>
    [RequiresDockerFact]
    public async Task AResend_IsAnnouncedAsANewOrder()
    {
        var (tenant, orderId, _) = await TenantAsync(Returned);
        var bus = new Bus();

        await using var write = fixture.CreateContext(tenant);
        var copy = await Resend(write, tenant, bus)
            .Handle(new ResendTrackedOrderCommand(orderId), CancellationToken.None);

        var arrival = Assert.Single(bus.Published);
        Assert.Equal(copy.Value, arrival.OrderId);
        Assert.Equal(tenant.UserId, arrival.EnteredBy);
    }

    /// <summary>
    /// A returned web order sent again, then edited: a piece the catalogue never knew stays — it has no product to pick
    /// again — and every piece keeps the web shop's options it came with.
    /// </summary>
    /// <summary>
    /// A returned web order without a phone the rule reads is not resent: its customer would be a WhatsApp record with
    /// no number, and no record stands without one.
    /// </summary>
    [RequiresDockerFact]
    public async Task AResendOfAWebOrderWithoutAPhone_IsRefused_AndMakesNoCustomer()
    {
        var tenant = FakeCurrentUser.ATenant();
        int sourceId;
        await using (var db = fixture.CreateContext(tenant))
        {
            var source = TrackedOrder.Import(
                902,
                new ChannelOrder(
                    "ikas-2",
                    "4411",
                    Now,
                    new OrderCustomer("Ayşe Yılmaz", "", "İstanbul", "Avcılar", "Merkez mah."),
                    [
                        new OrderLineDraft(
                            null,
                            "p-1",
                            "Harf Kolye",
                            null,
                            1,
                            1000m,
                            new LineAttributes("A"),
                            ExternalLineId: "l-1"
                        ),
                    ],
                    60m,
                    1060m,
                    OrderPaymentMethod.CashOnDelivery,
                    null,
                    null,
                    3,
                    TrackedOrderStatus.Returned,
                    new OrderShipment("DHL", "1", null, Now, null),
                    null,
                    Now
                ),
                Now
            );
            db.TrackedOrders.Add(source);
            await db.SaveChangesAsync();
            sourceId = source.Id;
        }

        await using (var write = fixture.CreateContext(tenant))
        {
            var result = await Resend(write, tenant)
                .Handle(new ResendTrackedOrderCommand(sourceId), CancellationToken.None);
            Assert.Equal(OrderTrackingErrors.PhoneMissing, result.Error);
        }

        await using var read = fixture.CreateContext(tenant);
        Assert.False(await read.WhatsAppCustomers.AnyAsync());
    }

    [RequiresDockerFact]
    public async Task AnEditedResendOfAWebOrder_KeepsEveryPieceAndItsOptions()
    {
        var tenant = FakeCurrentUser.ATenant();
        int sourceId;
        await using (var db = fixture.CreateContext(tenant))
        {
            var product = OrderCatalogProduct.FromChannel("p-1");
            product.TakeChannel("Harf Kolye", null, 1000m, null, true, []);
            db.OrderCatalogProducts.Add(product);
            await db.SaveChangesAsync();

            LineChoice[] charm = [new(LineField.Ignored, "1. CHARM", "Nazar")];
            var source = TrackedOrder.Import(
                901,
                new ChannelOrder(
                    "ikas-1",
                    "4410",
                    Now,
                    new OrderCustomer("Ayşe Yılmaz", "+905320001122", "İstanbul", "Avcılar", "Merkez mah."),
                    [
                        new OrderLineDraft(
                            product.Id,
                            "p-1",
                            "Harf Kolye",
                            null,
                            1,
                            1000m,
                            new LineAttributes("A Y", charm),
                            ExternalLineId: "l-1"
                        ),
                        new OrderLineDraft(
                            null,
                            "p-gone",
                            "Eski Bileklik",
                            null,
                            1,
                            800m,
                            new LineAttributes("M", charm),
                            ExternalLineId: "l-2"
                        ),
                    ],
                    60m,
                    1860m,
                    OrderPaymentMethod.CashOnDelivery,
                    null,
                    null,
                    3,
                    TrackedOrderStatus.Returned,
                    new OrderShipment("DHL", "1", null, Now, null),
                    null,
                    Now
                ),
                Now
            );
            db.TrackedOrders.Add(source);
            await db.SaveChangesAsync();
            sourceId = source.Id;
        }

        int resendId;
        await using (var write = fixture.CreateContext(tenant))
        {
            resendId = (
                await Resend(write, tenant).Handle(new ResendTrackedOrderCommand(sourceId), CancellationToken.None)
            ).Value;
        }

        await using (var write = fixture.CreateContext(tenant))
        {
            var lines = await write
                .TrackedOrders.Where(o => o.Id == resendId)
                .SelectMany(o => o.Lines)
                .OrderBy(l => l.Id)
                .ToListAsync();
            var edited = await new UpdateTrackedOrderCommandHandler(
                write,
                new FakeLocalizer(),
                new FixedTimeProvider(Now)
            ).Handle(
                new UpdateTrackedOrderCommand
                {
                    Id = resendId,
                    CustomerName = "Ayşe Yılmaz",
                    Phone = "0532 000 11 22",
                    City = "İstanbul",
                    District = "Avcılar",
                    AddressLine = "Yeni adres",
                    ShippingFee = 60m,
                    Lines =
                    [
                        .. lines.Select(l => new TrackedOrderLineRequest(
                            l.Id,
                            l.CatalogProductId,
                            2,
                            l.UnitPrice,
                            l.Personalization,
                            null,
                            false
                        )),
                    ],
                },
                CancellationToken.None
            );
            Assert.True(edited.IsSuccess);
        }

        await using var read = fixture.CreateContext(tenant);
        var pieces = await read
            .TrackedOrders.Where(o => o.Id == resendId)
            .SelectMany(o => o.Lines)
            .OrderBy(l => l.Id)
            .ToListAsync();
        Assert.Equal(["Harf Kolye", "Eski Bileklik"], pieces.Select(l => l.ProductName));
        Assert.All(pieces, l => Assert.Equal(2, l.Quantity));
        Assert.All(
            pieces,
            l => Assert.Equal("Nazar", Assert.Single(l.Choices, c => c.Field == LineField.Ignored).Value)
        );
        Assert.Equal("p-gone", pieces[1].ExternalProductId);
    }

    /// <summary>A new order cannot take a piece the catalogue does not know: there is no product to make it as.</summary>
    [RequiresDockerFact]
    public async Task ANewOrder_RefusesAPieceWithoutAProduct()
    {
        var tenant = FakeCurrentUser.ATenant();
        await using var write = fixture.CreateContext(tenant);
        var created = await new CreateTrackedOrderCommandHandler(
            write,
            tenant,
            new Bus(),
            new FakeLocalizer(),
            new FixedTimeProvider(Now)
        ).Handle(
            new CreateTrackedOrderCommand
            {
                CustomerName = "Ayşe Yılmaz",
                Phone = "0532 000 11 22",
                City = "İstanbul",
                District = "Avcılar",
                AddressLine = "Merkez mah.",
                Lines = [new TrackedOrderLineRequest(null, null, 1, 0m, null, null, false)],
            },
            CancellationToken.None
        );

        Assert.Contains("Lines[0].CatalogProductId", created.Error.ValidationErrors!.Keys);
    }
}
