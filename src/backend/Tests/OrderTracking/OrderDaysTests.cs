using FluentValidation.TestHelper;
using KuyumSmart.Application.Common.Extensions;
using KuyumSmart.Application.OrderTracking.Orders.RecordShipment;
using KuyumSmart.Application.OrderTracking.Orders.UpdateTrackedOrder;
using KuyumSmart.Application.OrderTracking.Orders.UpdateTrackedOrderTerms;
using KuyumSmart.Domain.OrderTracking;
using KuyumSmart.Tests.TestSupport;

namespace KuyumSmart.Tests.OrderTracking;

/// <summary>
/// An order's days in order: nothing happens to its parcel before the tenant's day the order was placed, the order day
/// is never moved past the parcel's, and "not before this day" is no earlier than the order — #1490, a return typed
/// eight days before its order.
/// </summary>
[Collection(SqlServerCollection.Name)]
public class OrderDaysTests(SqlServerFixture fixture)
{
    /// <summary>12:00 tenant time.</summary>
    private static readonly DateTimeOffset Now = new(2026, 10, 29, 9, 0, 0, TimeSpan.Zero);

    /// <summary>10:05 tenant time, the day of <see cref="Now"/>.</summary>
    private static readonly DateTimeOffset Placed = new(2026, 10, 29, 7, 5, 0, TimeSpan.Zero);

    private static readonly DateOnly OrderDay = new(2026, 10, 29);

    private async Task<(FakeCurrentUser Tenant, int Id)> SavedAsync(
        DateTimeOffset orderedAt,
        DateTimeOffset? shippedAt = null
    )
    {
        var tenant = FakeCurrentUser.ATenant();
        await using var db = fixture.CreateContext(tenant);
        var order = TrackedOrder
            .Enter(
                1490,
                orderedAt,
                new OrderCustomer(
                    "Rıza Suna",
                    "05411015536",
                    "İstanbul",
                    "Esenyurt",
                    "Barbaros Hayrettin Paşa mah."
                ),
                new OrderTerms(null, false, null, null),
                null,
                0m,
                null,
                [new OrderLineDraft(null, null, "Anne Çocuk Kolyesi", null, 1, 0m, new LineAttributes("B+R"))],
                1,
                orderedAt
            )
            .Value;
        if (shippedAt is not null)
            order.RecordShipment(new OrderShipment("DHL", "815962074690", null, shippedAt, null), orderedAt);
        db.TrackedOrders.Add(order);
        await db.SaveChangesAsync();
        return (tenant, order.Id);
    }

    private RecordTrackedOrderShipmentCommandValidator ShipmentValidator(FakeCurrentUser tenant) =>
        new(new FakeLocalizer(), new FixedTimeProvider(Now), fixture.CreateContext(tenant));

    [RequiresDockerFact]
    public async Task AReturnBeforeTheOrderDay_IsRefused_AndOneThatDay_IsTaken()
    {
        var (tenant, id) = await SavedAsync(Placed);
        var validator = ShipmentValidator(tenant);

        (
            await validator.TestValidateAsync(
                new RecordTrackedOrderShipmentCommand(id, null, null, null, null, new(2026, 10, 21))
            )
        ).ShouldHaveValidationErrorFor(x => x.ReturnedOn);
        // The day, not the hour: the tenant's midnight a picked day becomes is before 10:05, and still that day.
        (
            await validator.TestValidateAsync(
                new RecordTrackedOrderShipmentCommand(id, null, null, OrderDay, null, OrderDay)
            )
        ).ShouldNotHaveAnyValidationErrors();
    }

    /// <summary>An order placed at 00:30 tenant time is 21:30 UTC the day before: its day is the tenant's.</summary>
    [RequiresDockerFact]
    public async Task TheOrderDay_IsTheTenants()
    {
        var (tenant, id) = await SavedAsync(new DateTimeOffset(2026, 10, 28, 21, 30, 0, TimeSpan.Zero));
        var validator = ShipmentValidator(tenant);

        (
            await validator.TestValidateAsync(
                new RecordTrackedOrderShipmentCommand(id, null, null, null, null, new(2026, 10, 28))
            )
        ).ShouldHaveValidationErrorFor(x => x.ReturnedOn);
        (
            await validator.TestValidateAsync(new RecordTrackedOrderShipmentCommand(id, null, null, null, null, OrderDay))
        ).ShouldNotHaveAnyValidationErrors();
    }

    /// <summary>
    /// An order typed after its parcel went: the day it left is before the order's, and a delivery or a return runs from
    /// the day it left — the order's day only stands in while none is written.
    /// </summary>
    [RequiresDockerFact]
    public async Task AShipDayBeforeTheOrder_IsTaken_AndWhatFollowsRunsFromIt()
    {
        var (tenant, id) = await SavedAsync(Placed);
        var validator = ShipmentValidator(tenant);
        var left = new DateOnly(2026, 10, 27);

        (
            await validator.TestValidateAsync(new RecordTrackedOrderShipmentCommand(id, "DHL", "123", left, null))
        ).ShouldNotHaveAnyValidationErrors();
        (
            await validator.TestValidateAsync(
                new RecordTrackedOrderShipmentCommand(id, "DHL", "123", left, left.AddDays(1))
            )
        ).ShouldNotHaveAnyValidationErrors();
        (
            await validator.TestValidateAsync(
                new RecordTrackedOrderShipmentCommand(id, "DHL", "123", left, left.AddDays(-1))
            )
        ).ShouldHaveValidationErrorFor(x => x.DeliveredOn);
    }

    /// <summary>
    /// #1206, a typed order: DHL saved with the day cleared is refused on the ship day, and the same parcel with a day is
    /// taken — the day is the tenant's to give.
    /// </summary>
    [RequiresDockerFact]
    public async Task ACarrierWithNoDay_OnATypedOrder_AsksForTheShipDay()
    {
        var (tenant, id) = await SavedAsync(Placed);
        var validator = ShipmentValidator(tenant);

        (
            await validator.TestValidateAsync(new RecordTrackedOrderShipmentCommand(id, "DHL eCommerce", null, null, null))
        ).ShouldHaveValidationErrorFor(x => x.ShippedOn);
        (
            await validator.TestValidateAsync(
                new RecordTrackedOrderShipmentCommand(id, "DHL eCommerce", null, OrderDay, null)
            )
        ).ShouldNotHaveAnyValidationErrors();
    }

    [RequiresDockerFact]
    public async Task TheOrderDay_IsNotMovedPastTheParcels()
    {
        var shipped = new DateOnly(2026, 10, 25).AtTenantMidnight();
        var (tenant, id) = await SavedAsync(new DateTimeOffset(2026, 10, 22, 9, 0, 0, TimeSpan.Zero), shipped);
        await using var db = fixture.CreateContext(tenant);
        var validator = new UpdateTrackedOrderCommandValidator(new FakeLocalizer(), new FixedTimeProvider(Now), db);

        (
            await validator.TestValidateAsync(new UpdateTrackedOrderCommand { Id = id, OrderedAt = shipped.AddDays(1) })
        ).ShouldHaveValidationErrorFor(x => x.OrderedAt);
        (
            await validator.TestValidateAsync(
                new UpdateTrackedOrderCommand { Id = id, OrderedAt = shipped.AddHours(15) }
            )
        ).ShouldNotHaveValidationErrorFor(x => x.OrderedAt);
        // A ship-after day the order already passed, held or newly set.
        (
            await validator.TestValidateAsync(
                new UpdateTrackedOrderCommand { Id = id, SpecialShipDate = new(2026, 10, 21) }
            )
        ).ShouldHaveValidationErrorFor(x => x.SpecialShipDate);
        (
            await validator.TestValidateAsync(
                new UpdateTrackedOrderCommand
                {
                    Id = id,
                    OrderedAt = shipped,
                    SpecialShipDate = new(2026, 10, 24),
                }
            )
        ).ShouldHaveValidationErrorFor(x => x.SpecialShipDate);
    }

    [RequiresDockerFact]
    public async Task AShipAfterDayBeforeTheOrder_IsRefusedInTheDrawer()
    {
        var (tenant, id) = await SavedAsync(Placed);
        await using var db = fixture.CreateContext(tenant);
        var validator = new UpdateTrackedOrderTermsCommandValidator(new FakeLocalizer(), db);

        (
            await validator.TestValidateAsync(
                new UpdateTrackedOrderTermsCommand(id, new(2026, 10, 28), false, null, null, null)
            )
        ).ShouldHaveValidationErrorFor(x => x.SpecialShipDate);
        (
            await validator.TestValidateAsync(new UpdateTrackedOrderTermsCommand(id, OrderDay, false, null, null, null))
        ).ShouldNotHaveAnyValidationErrors();
    }
}
