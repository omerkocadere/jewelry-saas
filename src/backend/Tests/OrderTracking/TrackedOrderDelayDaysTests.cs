using KuyumSmart.Application.OrderTracking.Common;
using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Tests.OrderTracking;

/// <summary>
/// "Sevk gecikme": the days an order has waited to go, counted in tenant days — from the day it was due to leave, which
/// a ship-after date the customer asked for pushes later than the day it was placed.
/// </summary>
public class TrackedOrderDelayDaysTests
{
    private static readonly DateOnly Today = new(2026, 10, 15);

    /// <summary>Noon at the counter (UTC+3) on the given October day.</summary>
    private static DateTimeOffset NoonOn(int day) => new(2026, 10, day, 9, 0, 0, TimeSpan.Zero);

    private static TrackedOrder Order(
        DateTimeOffset orderedAt,
        DateOnly? shipAfter = null,
        TrackedOrderStatus status = TrackedOrderStatus.Open,
        DateTimeOffset? shippedAt = null,
        DateTimeOffset? cancelledAt = null
    )
    {
        var order = TrackedOrder.Import(
            1,
            new ChannelOrder(
                "o-1",
                "1001",
                orderedAt,
                new OrderCustomer("Naz Çalışkan", "05377778899", "İstanbul", "Başakşehir", "Gül sk. 3"),
                [
                    new OrderLineDraft(
                        7,
                        "p-1",
                        "Aile Kolyesi ( 3 harfli )",
                        "img-1",
                        1,
                        1859m,
                        new LineAttributes("N K C", [new(LineField.Size, "Zincir Uzunluğu", "50 cm")]),
                        ExternalLineId: "l-1"
                    ),
                ],
                0m,
                1859m,
                OrderPaymentMethod.CardOnDelivery,
                null,
                null,
                1,
                status,
                new OrderShipment(null, null, null, shippedAt, null),
                cancelledAt,
                null
            ),
            orderedAt
        );
        if (shipAfter is not null)
            order.EditTerms(new OrderTerms(shipAfter, false, null, null), null, orderedAt);
        return order;
    }

    [Fact]
    public void AnOrderStillHere_CountsTheTenantDaysSinceItWasPlaced()
    {
        var order = Order(NoonOn(12));

        Assert.Equal(3, TrackedOrderReadModel.DelayDays(order, Today));
    }

    [Fact]
    public void AnOrderPlacedToday_HasWaitedNoDays()
    {
        var order = Order(NoonOn(15));

        Assert.Equal(0, TrackedOrderReadModel.DelayDays(order, Today));
    }

    /// <summary>The tenant day turns at midnight on the counter's clock: 01:30 on the 15th is the 15th, not the 14th UTC.</summary>
    [Fact]
    public void TheDayTurnsAtMidnightInTheTenant_NotInUtc()
    {
        var order = Order(new DateTimeOffset(2026, 10, 14, 22, 30, 0, TimeSpan.Zero));

        Assert.Equal(0, TrackedOrderReadModel.DelayDays(order, Today));
    }

    /// <summary>The customer asked for it on the 30th: until then it has not waited at all, however old the order is.</summary>
    [Fact]
    public void AnOrderAskedToWait_ReadsZeroUntilItsDay()
    {
        var order = Order(NoonOn(12), shipAfter: new DateOnly(2026, 10, 30));

        Assert.Equal(0, TrackedOrderReadModel.DelayDays(order, Today));
        Assert.Equal(0, TrackedOrderReadModel.DelayDays(order, new DateOnly(2026, 10, 30)));
    }

    [Fact]
    public void AnOrderAskedToWait_CountsFromItsDay()
    {
        var order = Order(NoonOn(12), shipAfter: new DateOnly(2026, 10, 30));

        Assert.Equal(1, TrackedOrderReadModel.DelayDays(order, new DateOnly(2026, 10, 31)));
        Assert.Equal(4, TrackedOrderReadModel.DelayDays(order, new DateOnly(2026, 11, 3)));
    }

    /// <summary>A ship-after day already behind the order says nothing: it counts from the day it was placed.</summary>
    [Fact]
    public void AShipAfterDayBeforeTheOrder_ChangesNothing()
    {
        var order = Order(NoonOn(12), shipAfter: new DateOnly(2026, 10, 5));

        Assert.Equal(3, TrackedOrderReadModel.DelayDays(order, Today));
    }

    /// <summary>Once it has left, the count stops on the day it left and never runs on to today.</summary>
    [Fact]
    public void AnOrderThatLeft_StopsCountingOnTheDayItLeft()
    {
        var shipped = Order(NoonOn(10), status: TrackedOrderStatus.Shipped, shippedAt: NoonOn(12));
        var cancelled = Order(NoonOn(10), status: TrackedOrderStatus.Cancelled, cancelledAt: NoonOn(11));

        Assert.Equal(2, TrackedOrderReadModel.DelayDays(shipped, Today));
        Assert.Equal(1, TrackedOrderReadModel.DelayDays(cancelled, Today));
    }

    /// <summary>
    /// Gone on a day the web shop did not say — cancelled at the door, shipped with no parcel number: it is not still
    /// waiting, so it has no count, rather than one that grows every day.
    /// </summary>
    [Fact]
    public void AnOrderThatLeftOnAnUnknownDay_HasNoCount()
    {
        var cancelled = Order(NoonOn(10), status: TrackedOrderStatus.Cancelled);
        var shipped = Order(NoonOn(10), status: TrackedOrderStatus.Shipped);

        Assert.Null(TrackedOrderReadModel.DelayDays(cancelled, Today));
        Assert.Null(TrackedOrderReadModel.DelayDays(shipped, Today));
    }

    /// <summary>It left before the day it was asked to wait for: no negative days, just zero.</summary>
    [Fact]
    public void AnOrderShippedBeforeItsShipAfterDay_NeverGoesBelowZero()
    {
        var order = Order(
            NoonOn(10),
            shipAfter: new DateOnly(2026, 10, 30),
            status: TrackedOrderStatus.Shipped,
            shippedAt: NoonOn(12)
        );

        Assert.Equal(0, TrackedOrderReadModel.DelayDays(order, Today));
    }
}
