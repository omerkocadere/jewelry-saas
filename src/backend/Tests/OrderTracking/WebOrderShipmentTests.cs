using FluentValidation.TestHelper;
using KuyumSmart.Application.OrderTracking.Orders.RecordShipment;
using KuyumSmart.Domain.OrderTracking;
using KuyumSmart.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;

namespace KuyumSmart.Tests.OrderTracking;

/// <summary>
/// "Kargo bilgisi" on a web order: the dialog has no tracking-link box, so a save that keeps ikas's tracking number keeps
/// ikas's link, and a save that changes nothing leaves the order as ikas has it.
/// </summary>
[Collection(SqlServerCollection.Name)]
public class WebOrderShipmentTests(SqlServerFixture fixture)
{
    private static readonly DateTimeOffset Now = new(2026, 10, 26, 9, 0, 0, TimeSpan.Zero);

    private static TrackedOrder Delivered(
        string externalId,
        DateTimeOffset? shippedAt,
        DateTimeOffset? deliveredAt,
        TrackedOrderStatus status
    ) =>
        TrackedOrder.Import(
            600,
            new ChannelOrder(
                externalId,
                "4600",
                Now.AddDays(-5),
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
                OrderPaymentMethod.CashOnDelivery,
                null,
                null,
                1,
                status,
                new OrderShipment("DHL", "815962074690", "https://dhl.example/815962074690", shippedAt, deliveredAt),
                null,
                Now.AddDays(-1)
            ),
            Now.AddDays(-5)
        );

    /// <summary>A web order ikas reports delivered — by default with no day behind it, as ikas often does.</summary>
    private async Task<(FakeCurrentUser Tenant, int Id)> SavedAsync(
        DateTimeOffset? shippedAt = null,
        DateTimeOffset? deliveredAt = null,
        TrackedOrderStatus status = TrackedOrderStatus.Delivered
    )
    {
        var tenant = FakeCurrentUser.ATenant();
        await using var db = fixture.CreateContext(tenant);
        var order = Delivered("ikas-" + Guid.NewGuid().ToString("N")[..8], shippedAt, deliveredAt, status);
        db.TrackedOrders.Add(order);
        await db.SaveChangesAsync();
        return (tenant, order.Id);
    }

    [RequiresDockerFact]
    public async Task AParcelSavedAsIkasHasIt_KeepsTheLinkAndTheStatus_AndMarksNothing()
    {
        var (tenant, id) = await SavedAsync();
        int steps;
        await using (var db = fixture.CreateContext(tenant))
            steps = await db.TrackedOrders.Where(o => o.Id == id).SelectMany(o => o.Events).CountAsync();

        await using (var write = fixture.CreateContext(tenant))
        {
            var recorded = await new RecordTrackedOrderShipmentCommandHandler(write, new FixedTimeProvider(Now)).Handle(
                new RecordTrackedOrderShipmentCommand(id, "DHL", "815962074690", null, null),
                CancellationToken.None
            );
            Assert.True(recorded.IsSuccess);
        }

        await using var read = fixture.CreateContext(tenant);
        var order = await read.TrackedOrders.SingleAsync(o => o.Id == id);
        Assert.Equal(TrackedOrderStatus.Delivered, order.Status);
        Assert.Equal("https://dhl.example/815962074690", order.TrackingLink);
        Assert.Null(order.MarkedUpdatedAt);
        Assert.Equal(steps, await read.TrackedOrders.Where(o => o.Id == id).SelectMany(o => o.Events).CountAsync());
    }

    /// <summary>Another tracking number is another parcel: ikas's link does not follow it, and the order is marked.</summary>
    [RequiresDockerFact]
    public async Task AnotherTrackingNumber_DropsIkasLink_AndMarksTheOrder()
    {
        var (tenant, id) = await SavedAsync();

        await using (var write = fixture.CreateContext(tenant))
        {
            var recorded = await new RecordTrackedOrderShipmentCommandHandler(write, new FixedTimeProvider(Now)).Handle(
                new RecordTrackedOrderShipmentCommand(id, "Aras", "123", null, null),
                CancellationToken.None
            );
            Assert.True(recorded.IsSuccess);
        }

        await using var read = fixture.CreateContext(tenant);
        var order = await read.TrackedOrders.SingleAsync(o => o.Id == id);
        Assert.Null(order.TrackingLink);
        Assert.Equal(Now, order.MarkedUpdatedAt);
    }

    /// <summary>
    /// The dialog shows days; ikas's parcel has times. Saved with the same days, the parcel keeps ikas's instants — 09:12
    /// and 14:37 — so the save changes nothing, marks nothing and records nothing.
    /// </summary>
    [RequiresDockerFact]
    public async Task ADatedParcelSavedWithTheSameDays_ChangesNothing()
    {
        var shipped = new DateTimeOffset(2026, 10, 20, 9, 12, 0, TimeSpan.FromHours(3));
        var delivered = new DateTimeOffset(2026, 10, 22, 14, 37, 0, TimeSpan.FromHours(3));
        var (tenant, id) = await SavedAsync(shipped, delivered);
        int steps;
        await using (var db = fixture.CreateContext(tenant))
            steps = await db.TrackedOrders.Where(o => o.Id == id).SelectMany(o => o.Events).CountAsync();

        await using (var write = fixture.CreateContext(tenant))
        {
            var recorded = await new RecordTrackedOrderShipmentCommandHandler(write, new FixedTimeProvider(Now)).Handle(
                new RecordTrackedOrderShipmentCommand(
                    id,
                    "DHL",
                    "815962074690",
                    new DateOnly(2026, 10, 20),
                    new DateOnly(2026, 10, 22)
                ),
                CancellationToken.None
            );
            Assert.True(recorded.IsSuccess);
        }

        await using var read = fixture.CreateContext(tenant);
        var order = await read.TrackedOrders.SingleAsync(o => o.Id == id);
        Assert.Equal((shipped, delivered), (order.ShippedAt!.Value, order.DeliveredAt!.Value));
        Assert.Equal(TrackedOrderStatus.Delivered, order.Status);
        Assert.Null(order.MarkedUpdatedAt);
        Assert.Equal(steps, await read.TrackedOrders.Where(o => o.Id == id).SelectMany(o => o.Events).CountAsync());
    }

    /// <summary>
    /// A carrier set right on a parcel ikas reports delivered with no day: the dialog has no status box, so the
    /// delivered status stays — and the change marks the order.
    /// </summary>
    [RequiresDockerFact]
    public async Task ACarrierChangedOnADatelessDelivery_KeepsDelivered_AndMarksTheOrder()
    {
        var (tenant, id) = await SavedAsync();

        await using (var write = fixture.CreateContext(tenant))
        {
            var recorded = await new RecordTrackedOrderShipmentCommandHandler(write, new FixedTimeProvider(Now)).Handle(
                new RecordTrackedOrderShipmentCommand(id, "DHL eCommerce", "815962074690", null, null),
                CancellationToken.None
            );
            Assert.True(recorded.IsSuccess);
        }

        await using var read = fixture.CreateContext(tenant);
        var order = await read.TrackedOrders.SingleAsync(o => o.Id == id);
        Assert.Equal(("DHL eCommerce", TrackedOrderStatus.Delivered), (order.Carrier, order.Status));
        Assert.Equal(Now, order.MarkedUpdatedAt);
    }

    /// <summary>
    /// A carrier put right on a parcel ikas says has left, with no ship day on record, asks for no day: the day is ikas's to
    /// give, and the tenant has none to type. Not so where ikas still has the order open, nor where a day is on record —
    /// clearing it leaves a parcel with no day.
    /// </summary>
    [RequiresDockerFact]
    public async Task IkasHoldsTheShipDay_OnlyOfAParcelItSaysHasLeft_WithNoneOnRecord()
    {
        static RecordTrackedOrderShipmentCommand CarrierOnly(int id) =>
            new(id, "DHL eCommerce", "815962074690", null, null);
        RecordTrackedOrderShipmentCommandValidator ValidatorFor(FakeCurrentUser tenant) =>
            new(new FakeLocalizer(), new FixedTimeProvider(Now), fixture.CreateContext(tenant));

        var (leftTenant, leftId) = await SavedAsync(status: TrackedOrderStatus.Shipped);
        var (deliveredTenant, deliveredId) = await SavedAsync();
        var (returnedTenant, returnedId) = await SavedAsync(status: TrackedOrderStatus.Returned);
        var (openTenant, openId) = await SavedAsync(status: TrackedOrderStatus.Open);
        var (datedTenant, datedId) = await SavedAsync(new DateTimeOffset(2026, 10, 20, 9, 12, 0, TimeSpan.FromHours(3)));

        foreach (var (tenant, id) in new[] { (leftTenant, leftId), (deliveredTenant, deliveredId), (returnedTenant, returnedId) })
            (await ValidatorFor(tenant).TestValidateAsync(CarrierOnly(id))).ShouldNotHaveAnyValidationErrors();

        (await ValidatorFor(openTenant).TestValidateAsync(CarrierOnly(openId))).ShouldHaveValidationErrorFor(x => x.ShippedOn);
        (await ValidatorFor(datedTenant).TestValidateAsync(CarrierOnly(datedId))).ShouldHaveValidationErrorFor(x => x.ShippedOn);
    }
}
