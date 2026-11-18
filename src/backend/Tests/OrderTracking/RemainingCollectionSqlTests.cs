using System.Globalization;
using System.Threading.Channels;
using FluentValidation.TestHelper;
using KuyumSmart.Application.Common.Interfaces.OrderTracking;
using KuyumSmart.Application.OrderTracking.Common;
using KuyumSmart.Application.OrderTracking.Orders.CreateTrackedOrder;
using KuyumSmart.Application.OrderTracking.Orders.GetTrackedOrder;
using KuyumSmart.Application.OrderTracking.Orders.UpdatePayment;
using KuyumSmart.Application.OrderTracking.Orders.UpdateTrackedOrder;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.OrderTracking;
using KuyumSmart.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;

namespace KuyumSmart.Tests.OrderTracking;

/// <summary>
/// "Kalan tahsilat" against a real database: the table refuses a remainder on any order but a WhatsApp one paid by bank
/// transfer, and refuses that one without it; the payment command stores 0 on a switch to transfer, keeps a part, and
/// never gives a web order one.
/// </summary>
[Collection(SqlServerCollection.Name)]
public class RemainingCollectionSqlTests(SqlServerFixture fixture)
{
    private static readonly DateTimeOffset Now = new(2026, 11, 3, 9, 0, 0, TimeSpan.Zero);

    private static TrackedOrder Typed(OrderPaymentMethod? method) =>
        TrackedOrder
            .Enter(
                1,
                Now,
                new OrderCustomer("omer", "+905321234567", "Adana", "Aladağ", "Merkez mah."),
                new OrderTerms(null, false, null, null),
                method,
                0m,
                null,
                [new OrderLineDraft(null, null, "Harf Kolye", null, 1, 1500m, new LineAttributes("O"))],
                0,
                Now
            )
            .Value;

    /// <summary>A web order ikas says is paid by bank transfer (<c>MONEY_ORDER</c>).</summary>
    private static TrackedOrder WebByTransfer() =>
        TrackedOrder.Import(
            2,
            new ChannelOrder(
                "ikas-" + Guid.NewGuid().ToString("N")[..8],
                "4002",
                Now.AddDays(-1),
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
                        ExternalLineId: "l-1"
                    ),
                ],
                0m,
                1000m,
                OrderPaymentMethod.BankTransfer,
                null,
                null,
                1,
                TrackedOrderStatus.Open,
                new OrderShipment(null, null, null, null, null),
                null,
                Now
            ),
            Now
        );

    private sealed class Bus : IOrderArrivalBus
    {
        public ChannelReader<OrderArrival> Subscribe(int tenantId) => throw new NotSupportedException();

        public void Unsubscribe(int tenantId, ChannelReader<OrderArrival> reader) => throw new NotSupportedException();

        public void Publish(int tenantId, OrderArrival arrival) { }
    }

    /// <summary>A tenant with one catalogue product, for the create and edit forms' pieces.</summary>
    private async Task<FakeCurrentUser> TenantWithProductAsync()
    {
        var tenant = FakeCurrentUser.ATenant();
        await using var db = fixture.CreateContext(tenant);
        var product = OrderCatalogProduct.FromChannel("p-1");
        product.TakeChannel("Harf Kolye", null, 1000m, null, true, []);
        db.OrderCatalogProducts.Add(product);
        await db.SaveChangesAsync();
        return tenant;
    }

    /// <summary>A bank-transfer order of one piece at <paramref name="price"/>, through the create form's handler.</summary>
    private async Task<Result<int>> CreateAsync(FakeCurrentUser tenant, decimal price, decimal? remaining)
    {
        await using var write = fixture.CreateContext(tenant);
        var product = await write.OrderCatalogProducts.FirstAsync();
        return await new CreateTrackedOrderCommandHandler(
            write,
            tenant,
            new Bus(),
            new FakeLocalizer(),
            new FixedTimeProvider(Now)
        ).Handle(
            new CreateTrackedOrderCommand
            {
                CustomerName = "omer",
                Phone = "+905321234567",
                City = "Kocaeli",
                District = "Derince",
                AddressLine = "Merkez mah.",
                PaymentMethod = OrderPaymentMethod.BankTransfer,
                RemainingCollection = remaining,
                Lines = [new TrackedOrderLineRequest(null, product.Id, 1, price, null, null, false)],
            },
            CancellationToken.None
        );
    }

    /// <summary>The order as it is, its piece at <paramref name="price"/>, saved through the edit form's handler.</summary>
    private async Task<Result> EditAsync(
        FakeCurrentUser tenant,
        int id,
        decimal price,
        OrderPaymentMethod? method,
        decimal? remaining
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
                CustomerName = order.CustomerName,
                Phone = order.Phone,
                City = order.City,
                District = order.District,
                AddressLine = order.AddressLine,
                PaymentMethod = method,
                PaymentStatus = order.PaymentStatus,
                RemainingCollection = remaining,
                Lines =
                [
                    .. order.Lines.Select(l => new TrackedOrderLineRequest(
                        l.Id,
                        l.CatalogProductId!.Value,
                        l.Quantity,
                        price,
                        null,
                        null,
                        false
                    )),
                ],
            },
            CancellationToken.None
        );
    }

    private async Task<(decimal Total, decimal? Remaining, OrderPaymentMethod? Method)> HeldAsync(
        FakeCurrentUser tenant,
        int id
    )
    {
        await using var read = fixture.CreateContext(tenant);
        var order = await read.TrackedOrders.AsNoTracking().SingleAsync(o => o.Id == id);
        return (order.Total, order.RemainingCollection, order.PaymentMethod);
    }

    private async Task<int> SaveAsync(FakeCurrentUser tenant, TrackedOrder order)
    {
        await using var db = fixture.CreateContext(tenant);
        db.TrackedOrders.Add(order);
        await db.SaveChangesAsync();
        return order.Id;
    }

    private async Task<Result> UpdatePaymentAsync(
        FakeCurrentUser tenant,
        int id,
        OrderPaymentMethod? method,
        decimal? remaining = null
    )
    {
        await using var write = fixture.CreateContext(tenant);
        return await new UpdateTrackedOrderPaymentCommandHandler(write, new FixedTimeProvider(Now)).Handle(
            new UpdateTrackedOrderPaymentCommand(id, method, OrderPaymentStatus.Awaiting, remaining),
            CancellationToken.None
        );
    }

    private async Task<decimal?> RemainingOfAsync(FakeCurrentUser tenant, int id)
    {
        await using var read = fixture.CreateContext(tenant);
        var detail = await new GetTrackedOrderQueryHandler(read, tenant, new FixedTimeProvider(Now)).Handle(
            new GetTrackedOrderQuery(id),
            CancellationToken.None
        );
        return detail.Value.RemainingCollection;
    }

    private async Task<Exception?> RefusedAsync(FakeCurrentUser tenant, int id, string set)
    {
        await using var db = fixture.CreateContext(tenant);
        return await Record.ExceptionAsync(() =>
            db.Database.ExecuteSqlRawAsync(
                "UPDATE TrackedOrders SET " + set + " WHERE Id = " + id.ToString(CultureInfo.InvariantCulture)
            )
        );
    }

    /// <summary>The domain and the validator can be skipped by a script; the table cannot.</summary>
    [RequiresDockerFact]
    public async Task TheTable_RefusesARemainderOnACashOrder()
    {
        var tenant = FakeCurrentUser.ATenant();
        var id = await SaveAsync(tenant, Typed(OrderPaymentMethod.CashOnDelivery));

        var refused = await RefusedAsync(tenant, id, "RemainingCollection = 5");

        Assert.Contains("CK_TrackedOrders_RemainingCollection", refused?.Message);
    }

    [RequiresDockerFact]
    public async Task TheTable_RefusesARemainderOnAnOrderWithNoMethod_AndOnAWebOrderPaidByTransfer()
    {
        var tenant = FakeCurrentUser.ATenant();
        var none = await SaveAsync(tenant, Typed(null));
        var web = await SaveAsync(tenant, WebByTransfer());

        Assert.Contains(
            "CK_TrackedOrders_RemainingCollection",
            (await RefusedAsync(tenant, none, "RemainingCollection = 0"))?.Message
        );
        Assert.Contains(
            "CK_TrackedOrders_RemainingCollection",
            (await RefusedAsync(tenant, web, "RemainingCollection = 0"))?.Message
        );
        Assert.Null(await RemainingOfAsync(tenant, web));
    }

    [RequiresDockerFact]
    public async Task TheTable_RefusesABankTransferWhatsAppOrder_WithNoRemainderOrANegativeOne()
    {
        var tenant = FakeCurrentUser.ATenant();
        var id = await SaveAsync(tenant, Typed(OrderPaymentMethod.BankTransfer));

        Assert.Contains(
            "CK_TrackedOrders_RemainingCollection",
            (await RefusedAsync(tenant, id, "RemainingCollection = NULL"))?.Message
        );
        Assert.Contains(
            "CK_TrackedOrders_RemainingCollection",
            (await RefusedAsync(tenant, id, "RemainingCollection = -1"))?.Message
        );
        Assert.Null(await RefusedAsync(tenant, id, "RemainingCollection = 750"));
    }

    /// <summary>The table holds the upper bound too: a remainder above the order total is refused, the total itself is not.</summary>
    [RequiresDockerFact]
    public async Task TheTable_RefusesARemainderAboveTheTotal_ButTakesTheTotalItself()
    {
        var tenant = FakeCurrentUser.ATenant();
        var id = await SaveAsync(tenant, Typed(OrderPaymentMethod.BankTransfer));

        Assert.Contains(
            "CK_TrackedOrders_RemainingCollection",
            (await RefusedAsync(tenant, id, "RemainingCollection = 1500.01"))?.Message
        );
        Assert.Null(await RefusedAsync(tenant, id, "RemainingCollection = 1500"));
    }

    /// <summary>The create form: a bank-transfer order with its part left for the door, stored as typed.</summary>
    [RequiresDockerFact]
    public async Task CreatingABankTransferOrder_StoresTheRemainderTyped_AndZeroWhenNoneIsTyped()
    {
        var tenant = await TenantWithProductAsync();

        var part = await CreateAsync(tenant, 1500m, 750m);
        var whole = await CreateAsync(tenant, 1500m, null);

        Assert.True(part.IsSuccess);
        Assert.Equal(750m, await RemainingOfAsync(tenant, part.Value));
        Assert.True(whole.IsSuccess);
        Assert.Equal(0m, await RemainingOfAsync(tenant, whole.Value));
    }

    [RequiresDockerFact]
    public async Task CreatingAnOrder_RefusesARemainderAboveItsTotal_AndSavesNothing()
    {
        var tenant = await TenantWithProductAsync();

        var refused = await CreateAsync(tenant, 1500m, 1500.01m);

        Assert.Equal(OrderTrackingErrors.RemainingAboveTotal, refused.Error);
        await using var read = fixture.CreateContext(tenant);
        Assert.False(await read.TrackedOrders.AnyAsync());
    }

    /// <summary>The edit form: the remainder changes with the order payment, and leaving transfer clears it.</summary>
    [RequiresDockerFact]
    public async Task EditingAnOrder_ChangesItsRemainder_AndClearsItOnLeavingTransfer()
    {
        var tenant = await TenantWithProductAsync();
        var id = (await CreateAsync(tenant, 1500m, 750m)).Value;

        Assert.True((await EditAsync(tenant, id, 1500m, OrderPaymentMethod.BankTransfer, 400m)).IsSuccess);
        Assert.Equal(400m, await RemainingOfAsync(tenant, id));

        Assert.True((await EditAsync(tenant, id, 1500m, OrderPaymentMethod.CashOnDelivery, null)).IsSuccess);
        Assert.Null(await RemainingOfAsync(tenant, id));
    }

    /// <summary>
    /// A price cut that leaves the kept remainder above the new total, no amount sent (the form hides the box with DHL's
    /// export off), is saved with the remainder brought down to the new total.
    /// </summary>
    [RequiresDockerFact]
    public async Task AnEditThatLowersTheTotalBelowTheKeptRemainder_ClampsItToTheNewTotal()
    {
        var tenant = await TenantWithProductAsync();
        var id = (await CreateAsync(tenant, 1500m, 750m)).Value;

        var edited = await EditAsync(tenant, id, 500m, OrderPaymentMethod.BankTransfer, null);

        Assert.True(edited.IsSuccess, edited.IsFailure ? edited.Error.Code : null);
        Assert.Equal((500m, 500m, OrderPaymentMethod.BankTransfer), await HeldAsync(tenant, id));
    }

    /// <summary>An amount sent above the new total is refused whole: the remainder, the total and the pieces stay.</summary>
    [RequiresDockerFact]
    public async Task AnEditNamingARemainderAboveTheNewTotal_IsRefused_AndTheRowIsUntouched()
    {
        var tenant = await TenantWithProductAsync();
        var id = (await CreateAsync(tenant, 1500m, 750m)).Value;

        var refused = await EditAsync(tenant, id, 500m, OrderPaymentMethod.BankTransfer, 750m);

        Assert.Equal(OrderTrackingErrors.RemainingAboveTotal, refused.Error);
        Assert.Equal((1500m, 750m, OrderPaymentMethod.BankTransfer), await HeldAsync(tenant, id));
        await using var read = fixture.CreateContext(tenant);
        var piece = await read.TrackedOrders.Where(o => o.Id == id).SelectMany(o => o.Lines).SingleAsync();
        Assert.Equal(1500m, piece.UnitPrice);
    }

    [RequiresDockerFact]
    public async Task UpdatePayment_ToBankTransfer_StoresZero()
    {
        var tenant = FakeCurrentUser.ATenant();
        var id = await SaveAsync(tenant, Typed(OrderPaymentMethod.CashOnDelivery));
        Assert.Null(await RemainingOfAsync(tenant, id));

        var changed = await UpdatePaymentAsync(tenant, id, OrderPaymentMethod.BankTransfer);

        Assert.True(changed.IsSuccess);
        Assert.Equal(0m, await RemainingOfAsync(tenant, id));
    }

    [RequiresDockerFact]
    public async Task UpdatePayment_KeepsAPart_AndClearsItOnLeavingTransfer()
    {
        var tenant = FakeCurrentUser.ATenant();
        var id = await SaveAsync(tenant, Typed(OrderPaymentMethod.CashOnDelivery));

        Assert.True((await UpdatePaymentAsync(tenant, id, OrderPaymentMethod.BankTransfer, 750m)).IsSuccess);
        Assert.Equal(750m, await RemainingOfAsync(tenant, id));

        // The money came, nothing else said: the remainder stays.
        Assert.True((await UpdatePaymentAsync(tenant, id, OrderPaymentMethod.BankTransfer)).IsSuccess);
        Assert.Equal(750m, await RemainingOfAsync(tenant, id));

        Assert.True((await UpdatePaymentAsync(tenant, id, OrderPaymentMethod.CardOnDelivery)).IsSuccess);
        Assert.Null(await RemainingOfAsync(tenant, id));
    }

    [RequiresDockerFact]
    public async Task UpdatePayment_RefusesARemainderAboveTheTotal_AndLeavesTheOrderAsItWas()
    {
        var tenant = FakeCurrentUser.ATenant();
        var id = await SaveAsync(tenant, Typed(OrderPaymentMethod.CashOnDelivery));

        var refused = await UpdatePaymentAsync(tenant, id, OrderPaymentMethod.BankTransfer, 1500.01m);

        Assert.Equal(OrderTrackingErrors.RemainingAboveTotal, refused.Error);
        Assert.Null(await RemainingOfAsync(tenant, id));
        await using var read = fixture.CreateContext(tenant);
        Assert.Equal(
            OrderPaymentMethod.CashOnDelivery,
            (await read.TrackedOrders.SingleAsync(o => o.Id == id)).PaymentMethod
        );
    }

    /// <summary>ikas's <c>MONEY_ORDER</c> is a bank transfer on a web order, which has nothing left for the door.</summary>
    [RequiresDockerFact]
    public async Task AWebOrderPaidByTransfer_NeverHoldsARemainder_NotEvenByTheTenant()
    {
        var tenant = FakeCurrentUser.ATenant();
        var id = await SaveAsync(tenant, WebByTransfer());

        Assert.Null(await RemainingOfAsync(tenant, id));
        Assert.True((await UpdatePaymentAsync(tenant, id, OrderPaymentMethod.BankTransfer)).IsSuccess);
        Assert.Null(await RemainingOfAsync(tenant, id));

        var refused = await UpdatePaymentAsync(tenant, id, OrderPaymentMethod.BankTransfer, 100m);
        Assert.Equal(OrderTrackingErrors.RemainingOnlyForTransfer, refused.Error);
    }

    [Fact]
    public async Task TheValidator_RefusesARemainderOffTransfer_AndOneBelowZeroOrAboveTheLimit()
    {
        var validator = new UpdateTrackedOrderPaymentCommandValidator(new FakeLocalizer());

        (
            await validator.TestValidateAsync(
                new UpdateTrackedOrderPaymentCommand(1, OrderPaymentMethod.BankTransfer, null, 100m)
            )
        ).ShouldNotHaveValidationErrorFor(c => c.RemainingCollection);
        (
            await validator.TestValidateAsync(
                new UpdateTrackedOrderPaymentCommand(1, OrderPaymentMethod.BankTransfer, null, -1m)
            )
        ).ShouldHaveValidationErrorFor(c => c.RemainingCollection);
        (
            await validator.TestValidateAsync(
                new UpdateTrackedOrderPaymentCommand(1, OrderPaymentMethod.BankTransfer, null, 10_000_001m)
            )
        ).ShouldHaveValidationErrorFor(c => c.RemainingCollection);
        (
            await validator.TestValidateAsync(
                new UpdateTrackedOrderPaymentCommand(1, OrderPaymentMethod.CashOnDelivery, null, 100m)
            )
        )
            .ShouldHaveValidationErrorFor(c => c.RemainingCollection)
            .WithErrorMessage("Validation.OrderTracking.RemainingCollection.OnlyForTransfer");
        (
            await validator.TestValidateAsync(new UpdateTrackedOrderPaymentCommand(1, null, null, null))
        ).ShouldNotHaveValidationErrorFor(c => c.RemainingCollection);
    }
}
