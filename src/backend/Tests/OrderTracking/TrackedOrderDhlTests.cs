using KuyumSmart.Domain.OrderTracking;
using KuyumSmart.Tests.TestSupport;

namespace KuyumSmart.Tests.OrderTracking;

/// <summary>
/// An order holding the parcel DHL's export tied to it: DHL's step sets where the order stands, its sentence is kept beside
/// it, and neither ikas nor the "Kargo bilgisi" dialog rewrites the parcel — ikas still cancels.
/// </summary>
public class TrackedOrderDhlTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 3, 9, 0, 0, TimeSpan.Zero);

    private static readonly DateTimeOffset ShippedAt = new(2026, 10, 30, 0, 0, 0, TimeSpan.FromHours(3));

    private static readonly DateTimeOffset DeliveredAt = new(2026, 11, 1, 0, 0, 0, TimeSpan.FromHours(3));

    private const string Number = "123456789012";

    private static DhlParcelState Delivered() =>
        new(Number, ShippedAt, DeliveredAt, null, CarrierStep.Delivered, "Teslim Edildi");

    private static DhlParcelState Undelivered() =>
        new(Number, ShippedAt, null, null, CarrierStep.Undelivered, "Teslim Edilemedi");

    private static OrderLineDraft Piece() =>
        new(null, null, "Harf Kolye", null, 1, 1500m, new LineAttributes("O"), ExternalLineId: "l-1");

    /// <summary>A WhatsApp order, open.</summary>
    private static TrackedOrder Typed() =>
        TrackedOrder
            .Enter(
                1,
                Now.AddDays(-5),
                new OrderCustomer("Ayşe Yılmaz", "+905321234567", "Afyonkarahisar", "Merkez", "Merkez mah."),
                new OrderTerms(null, false, null, null),
                OrderPaymentMethod.CashOnDelivery,
                0m,
                null,
                [Piece()],
                1,
                Now.AddDays(-5)
            )
            .Value;

    private static ChannelOrder Channel(
        TrackedOrderStatus status = TrackedOrderStatus.Open,
        string? tracking = null,
        DateTimeOffset? changedAt = null,
        DateTimeOffset? cancelledAt = null
    ) =>
        new(
            "o-1",
            "2822",
            Now.AddDays(-5),
            new OrderCustomer("Naz Çalışkan", "05377778899", "İstanbul", "Başakşehir", "Gül sk. 3"),
            [Piece()],
            0m,
            1500m,
            OrderPaymentMethod.CardOnDelivery,
            null,
            null,
            1,
            status,
            new OrderShipment(
                tracking is null ? null : "Aras Kargo",
                tracking,
                tracking is null ? null : $"https://kargo.example/{tracking}",
                tracking is null ? null : Now.AddDays(-2),
                null
            ),
            cancelledAt,
            changedAt
        );

    /// <summary>A web order, read from ikas as <paramref name="status"/>, optionally marked "Güncellendi".</summary>
    private static TrackedOrder Web(
        bool marked = false,
        TrackedOrderStatus status = TrackedOrderStatus.Open,
        string? tracking = null
    )
    {
        var order = TrackedOrder.Import(7, Channel(status, tracking, Now.AddDays(-3)), Now.AddDays(-3));
        if (marked)
            order.SetMarkedUpdated(true, Now.AddDays(-3));
        return order;
    }

    private static IEnumerable<TrackedOrderEvent> Steps(TrackedOrder order, TrackedOrderEventKind kind) =>
        order.Events.Where(e => e.Kind == kind);

    [Fact]
    public void TakingADeliveredParcel_DeliversTheOrder()
    {
        var order = Typed();

        Assert.True(order.TakeDhlParcel(5, Delivered(), Now).IsSuccess);

        Assert.Equal(TrackedOrderStatus.Delivered, order.Status);
        Assert.Equal(DeliveredAt, order.DeliveredAt);
        Assert.Equal(ShippedAt, order.ShippedAt);
        Assert.Equal("DHL eCommerce", order.Carrier);
        Assert.Equal(Number, order.TrackingNumber);
        Assert.Null(order.TrackingLink);
        Assert.Equal(5, order.DhlParcelId);
        Assert.True(order.HoldsDhlParcel);
        Assert.Equal(CarrierStep.Delivered, order.CarrierStep);
        Assert.Equal("Teslim Edildi", order.CarrierStatusText);
        Assert.Equal(Now, order.CarrierStatusAt);
        Assert.Equal(Now, order.LastActivityAt);
        Assert.Contains(Number, order.NumberSearchKey);
        Assert.Equal(
            "Delivered|Teslim Edildi",
            Assert.Single(Steps(order, TrackedOrderEventKind.DhlParcelTaken)).Detail
        );
    }

    /// <summary>
    /// A delivered step never leaves the order without a delivered day: a row without one takes the moment the panel
    /// learned it, and keeps it on the next upload rather than moving it.
    /// </summary>
    [Fact]
    public void ADeliveredStepWithoutADay_IsDeliveredWhenLearned()
    {
        var order = Typed();
        var undated = Delivered() with { DeliveredAt = null };

        order.TakeDhlParcel(5, undated, Now);

        Assert.Equal((TrackedOrderStatus.Delivered, Now), (order.Status, order.DeliveredAt!.Value));

        order.TakeDhlParcel(5, undated, Now.AddHours(1));

        Assert.Equal(Now, order.DeliveredAt);
        Assert.Single(Steps(order, TrackedOrderEventKind.DhlParcelTaken));
    }

    /// <summary>A parcel without a tracking number is none: the order is left as it was.</summary>
    [Fact]
    public void AParcelWithoutANumber_IsRefused()
    {
        var order = Typed();

        Assert.Equal(
            OrderTrackingErrors.DhlParcelIncomplete,
            order.TakeDhlParcel(5, Delivered() with { TrackingNumber = " " }, Now).Error
        );
        Assert.False(order.HoldsDhlParcel);
        Assert.Equal(TrackedOrderStatus.Open, order.Status);
    }

    /// <summary>A new sentence on the same step is a step of the history: the spec's "each change of sentence".</summary>
    [Fact]
    public void ANewSentenceOnTheSameStep_IsRecorded()
    {
        var order = Typed();
        var onTheRoad = new DhlParcelState(Number, ShippedAt, null, null, CarrierStep.InTransit, "Transfer Aşamasında");
        order.TakeDhlParcel(5, onTheRoad, Now);

        order.TakeDhlParcel(5, onTheRoad with { StatusText = "Gümrükte Bekliyor" }, Now.AddHours(1));

        Assert.Equal(
            ["InTransit|Transfer Aşamasında", "InTransit|Gümrükte Bekliyor"],
            Steps(order, TrackedOrderEventKind.DhlParcelTaken).Select(e => e.Detail)
        );
        Assert.Equal(Now.AddHours(1), order.CarrierStatusAt);
    }

    /// <summary>
    /// A delivered day DHL fills in later, on a step and a sentence that stay — one DHL starts writing tomorrow, read as
    /// on its way — moves the order to delivered, and that change of status is a step of the history.
    /// </summary>
    [Fact]
    public void ADayThatChangesTheStatus_IsRecorded()
    {
        var order = Typed();
        var unknown = new DhlParcelState(Number, ShippedAt, null, null, CarrierStep.InTransit, "Komşuya Bırakıldı");
        order.TakeDhlParcel(5, unknown, Now);

        order.TakeDhlParcel(5, unknown with { DeliveredAt = DeliveredAt }, Now.AddHours(1));

        Assert.Equal(TrackedOrderStatus.Delivered, order.Status);
        Assert.Equal(2, Steps(order, TrackedOrderEventKind.DhlParcelTaken).Count());
        Assert.Equal(Now, order.CarrierStatusAt);

        order.TakeDhlParcel(5, unknown with { DeliveredAt = DeliveredAt }, Now.AddHours(2));

        Assert.Equal(2, Steps(order, TrackedOrderEventKind.DhlParcelTaken).Count());
    }

    [Fact]
    public void AnUndeliveredParcel_KeepsTheOrderShipped_WithDhlsSentence()
    {
        var order = Typed();

        order.TakeDhlParcel(5, Undelivered(), Now);

        Assert.Equal(TrackedOrderStatus.Shipped, order.Status);
        Assert.Equal(CarrierStep.Undelivered, order.CarrierStep);
        Assert.Equal("Teslim Edilemedi", order.CarrierStatusText);
        Assert.Null(order.DeliveredAt);
    }

    /// <summary>A returned parcel — the return reached the sender — makes the order returned.</summary>
    [Fact]
    public void AReturnedParcel_ReturnsTheOrder()
    {
        var order = Typed();

        order.TakeDhlParcel(
            5,
            new DhlParcelState(Number, ShippedAt, null, DeliveredAt, CarrierStep.Returned, "Geri Geliyor"),
            Now
        );

        Assert.Equal(TrackedOrderStatus.Returned, order.Status);
        Assert.Equal(DeliveredAt, order.ReturnedAt);
    }

    /// <summary>
    /// The next export's row of the same parcel moves the order on and says so; the same row again changes nothing, not
    /// even the moment DHL's sentence was read.
    /// </summary>
    [Fact]
    public void TheSameParcelAgain_MovesTheOrderOn_AndRecordsOnlyAChange()
    {
        var order = Typed();
        order.TakeDhlParcel(5, Undelivered(), Now);

        Assert.True(order.TakeDhlParcel(5, Undelivered(), Now.AddHours(1)).IsSuccess);
        Assert.Equal(Now, order.CarrierStatusAt);
        Assert.Single(Steps(order, TrackedOrderEventKind.DhlParcelTaken));

        Assert.True(order.TakeDhlParcel(5, Delivered(), Now.AddHours(2)).IsSuccess);
        Assert.Equal(TrackedOrderStatus.Delivered, order.Status);
        Assert.Equal(Now.AddHours(2), order.CarrierStatusAt);
        Assert.Equal(
            ["Undelivered|Teslim Edilemedi", "Delivered|Teslim Edildi"],
            Steps(order, TrackedOrderEventKind.DhlParcelTaken).Select(e => e.Detail)
        );
    }

    /// <summary>Taking DHL's parcel is no hand edit: a web order is not marked "Güncellendi" by it.</summary>
    [Fact]
    public void TakingAParcel_DoesNotMarkAWebOrder()
    {
        var order = Web();

        order.TakeDhlParcel(5, Delivered(), Now);

        Assert.False(order.IsMarkedUpdated);
    }

    [Fact]
    public void AParcelOnACancelledOrder_KeepsItCancelled_AndRaisesTheDhlConflict()
    {
        var order = Typed();
        var reason = TestChoices.Reason();
        order.Cancel(Now.AddDays(-1), reason);
        Assert.False(order.HasDhlConflict);

        Assert.True(order.TakeDhlParcel(5, Delivered(), Now).IsSuccess);

        Assert.Equal(TrackedOrderStatus.Cancelled, order.Status);
        Assert.Equal((int?)reason.Id, order.CancelReasonId);
        Assert.Equal(CarrierStep.Delivered, order.CarrierStep);
        Assert.Equal(Number, order.TrackingNumber);
        Assert.True(order.HasDhlConflict);
        // A typed order has no web shop to be out of step with: the parcel is the DHL conflict alone.
        Assert.False(order.HasChannelConflict);
    }

    /// <summary>
    /// The two conflicts are two questions with two answers — "close it in ikas" and "stop the parcel" — so one order may be
    /// in both: cancelled here while ikas has it shipped, and DHL holds a parcel of it too.
    /// </summary>
    [Fact]
    public void AWebOrderCancelledHere_CanBeInTheIkasConflictAndTheDhlOneAtOnce()
    {
        var order = Web(status: TrackedOrderStatus.Shipped, tracking: "999");
        order.TakeDhlParcel(5, Delivered(), Now);

        Assert.True(order.Cancel(Now.AddHours(1), TestChoices.Reason()).IsSuccess);

        Assert.True(order.HasChannelConflict);
        Assert.True(order.HasDhlConflict);
    }

    [Fact]
    public void AnOrderWithAParcel_RefusesASecond()
    {
        var order = Typed();
        order.TakeDhlParcel(5, Delivered(), Now);

        var second = order.TakeDhlParcel(6, Undelivered() with { TrackingNumber = "999999999999" }, Now);

        Assert.Equal(OrderTrackingErrors.DhlOrderHasParcel, second.Error);
        Assert.Equal(5, order.DhlParcelId);
        Assert.Equal(Number, order.TrackingNumber);
    }

    [Fact]
    public void TheDialog_CannotRewriteDhlsParcel()
    {
        var order = Web();
        order.TakeDhlParcel(5, Undelivered(), Now);
        var steps = order.Events.Count;

        var typed = order.RecordShipment(
            new OrderShipment("Aras Kargo", "999", null, Now, Now.AddDays(1)),
            Now.AddHours(1)
        );

        Assert.Equal(OrderTrackingErrors.DhlParcelLocked, typed.Error);
        Assert.Equal(("DHL eCommerce", Number), (order.Carrier, order.TrackingNumber));
        Assert.Equal((ShippedAt, (DateTimeOffset?)null), (order.ShippedAt!.Value, order.DeliveredAt));
        Assert.Equal(TrackedOrderStatus.Shipped, order.Status);
        Assert.Equal(steps, order.Events.Count);
        Assert.False(order.IsMarkedUpdated);
    }

    /// <summary>
    /// ikas reports its own parcel, shipped under another number: the order keeps DHL's — unmarked, where ikas owns the
    /// rest of the order, and marked "Güncellendi", where it only fills an empty field — and no step says ikas changed
    /// it. ikas's own status is still kept.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Ikas_DoesNotOverwriteDhlsParcel(bool marked)
    {
        var order = Web(marked);
        order.TakeDhlParcel(5, Delivered(), Now);
        var steps = order.Events.Count;

        order.ApplyChannel(Channel(TrackedOrderStatus.Shipped, "999", Now.AddHours(1)), Now.AddHours(1));

        Assert.Equal(("DHL eCommerce", Number, (string?)null), (order.Carrier, order.TrackingNumber, order.TrackingLink));
        Assert.Equal((ShippedAt, DeliveredAt), (order.ShippedAt!.Value, order.DeliveredAt!.Value));
        Assert.Equal(TrackedOrderStatus.Delivered, order.Status);
        Assert.Equal(TrackedOrderStatus.Shipped, order.ChannelStatus);
        Assert.Equal(Now.AddHours(1), order.ChannelChangedAt);
        Assert.Equal(steps, order.Events.Count);
        Assert.Equal(marked, order.IsMarkedUpdated);
    }

    /// <summary>ikas's change to what it owns beside the parcel is still taken, and its step does not name the parcel.</summary>
    [Fact]
    public void Ikas_StillWritesTheRestOfTheOrder()
    {
        var order = Web();
        order.TakeDhlParcel(5, Delivered(), Now);

        order.ApplyChannel(
            Channel(TrackedOrderStatus.Shipped, "999", Now.AddHours(1)) with
            {
                Total = 1600m,
            },
            Now.AddHours(1)
        );

        Assert.Equal(1600m, order.Total);
        Assert.Equal(TrackedOrderStatus.Delivered, order.Status);
        var step = order.Events.Last();
        Assert.Equal(TrackedOrderEventKind.ChannelUpdated, step.Kind);
        Assert.Equal("Amount", step.Detail);
    }

    /// <summary>
    /// A cancel is not parcel data: ikas cancels an order whose parcel is on its way or delivered, which keeps DHL's
    /// parcel and shows the conflict — unmarked and marked alike.
    /// </summary>
    [Theory]
    [InlineData(false, CarrierStep.Delivered)]
    [InlineData(true, CarrierStep.Delivered)]
    [InlineData(false, CarrierStep.Undelivered)]
    [InlineData(true, CarrierStep.Undelivered)]
    public void IkasCancel_StillCancelsAnOrderWithADhlParcel(bool marked, CarrierStep step)
    {
        var order = Web(marked);
        order.TakeDhlParcel(5, step == CarrierStep.Delivered ? Delivered() : Undelivered(), Now);

        order.ApplyChannel(
            Channel(TrackedOrderStatus.Cancelled, changedAt: Now.AddHours(1), cancelledAt: Now.AddHours(1)),
            Now.AddHours(1)
        );

        Assert.Equal(TrackedOrderStatus.Cancelled, order.Status);
        Assert.Null(order.CancelReasonId);
        Assert.Equal(SystemCancelReason.ChannelCancelled, order.CancelSystemReason);
        Assert.Equal(Now.AddHours(1), order.CancelledAt);
        Assert.Equal((5, Number), (order.DhlParcelId!.Value, order.TrackingNumber));
        Assert.Equal(step, order.CarrierStep);
        // ikas cancelled it too, so nothing is left to close there; the parcel is the DHL conflict, alone.
        Assert.False(order.HasChannelConflict);
        Assert.True(order.HasDhlConflict);
    }

    /// <summary>
    /// A parcel that came back outlives ikas's cancel — ikas closing an order it refunds, catching up — unmarked and marked
    /// alike: the order stays returned, with no conflict (ikas has closed it), and ikas's status is kept.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void IkasCancel_LeavesAReturnedParcelReturned(bool marked)
    {
        var order = Web(marked);
        order.TakeDhlParcel(
            5,
            new DhlParcelState(Number, ShippedAt, null, DeliveredAt, CarrierStep.Returned, "Geri Geliyor"),
            Now
        );

        order.ApplyChannel(
            Channel(TrackedOrderStatus.Cancelled, changedAt: Now.AddHours(1), cancelledAt: Now.AddHours(1)),
            Now.AddHours(1)
        );

        Assert.Equal(TrackedOrderStatus.Returned, order.Status);
        Assert.Null(order.CancelReasonId);
        Assert.Null(order.CancelSystemReason);
        Assert.Null(order.CancelledAt);
        Assert.Equal(TrackedOrderStatus.Cancelled, order.ChannelStatus);
        Assert.False(order.HasChannelConflict);
        Assert.False(order.HasDhlConflict);
    }

    /// <summary>A cancel taken back puts the order where DHL's parcel stands, not where ikas's status would.</summary>
    [Fact]
    public void Reopened_TheOrderStandsWhereDhlsParcelIs()
    {
        var order = Web(status: TrackedOrderStatus.Shipped, tracking: "999");
        order.TakeDhlParcel(5, Delivered(), Now);
        order.Cancel(Now.AddHours(1), TestChoices.Reason());

        Assert.True(order.Reopen(Now.AddHours(2)).IsSuccess);

        Assert.Equal(TrackedOrderStatus.Delivered, order.Status);
    }

    [Fact]
    public void DroppingTheParcel_LeavesAWhatsAppOrderOpen()
    {
        var order = Typed();
        order.TakeDhlParcel(5, Delivered(), Now);

        Assert.True(order.DropDhlParcel(Now.AddHours(1)).IsSuccess);

        Assert.Equal(TrackedOrderStatus.Open, order.Status);
        Assert.False(order.HoldsDhlParcel);
        Assert.Null(order.DhlParcelId);
        Assert.Null(order.CarrierStep);
        Assert.Null(order.CarrierStatusText);
        Assert.Null(order.CarrierStatusAt);
        Assert.Null(order.Carrier);
        Assert.Null(order.TrackingNumber);
        Assert.Null(order.ShippedAt);
        Assert.Null(order.DeliveredAt);
        Assert.DoesNotContain(Number, order.NumberSearchKey);
        Assert.Equal(TrackedOrderEventKind.DhlParcelDropped, order.Events.Last().Kind);
    }

    [Fact]
    public void DroppingTheParcel_LeavesAWebOrderAtIkasStatus()
    {
        var order = Web(status: TrackedOrderStatus.Shipped, tracking: "999");
        order.TakeDhlParcel(5, Delivered(), Now);

        Assert.True(order.DropDhlParcel(Now.AddHours(1)).IsSuccess);

        Assert.Equal(TrackedOrderStatus.Shipped, order.Status);
        Assert.Null(order.TrackingNumber);
        Assert.Equal(TrackedOrderEventKind.DhlParcelDropped, order.Events.Last().Kind);

        order.ApplyChannel(Channel(TrackedOrderStatus.Shipped, "999", Now.AddHours(2)), Now.AddHours(2));

        Assert.Equal(("Aras Kargo", "999"), (order.Carrier, order.TrackingNumber));
    }

    /// <summary>A dropped cancelled order stays cancelled, its reason with it.</summary>
    [Fact]
    public void DroppingTheParcel_KeepsACancelledOrderCancelled()
    {
        var order = Typed();
        var reason = TestChoices.Reason();
        order.Cancel(Now.AddDays(-1), reason);
        order.TakeDhlParcel(5, Delivered(), Now);

        order.DropDhlParcel(Now.AddHours(1));

        Assert.Equal((TrackedOrderStatus.Cancelled, (int?)reason.Id), (order.Status, order.CancelReasonId));
        Assert.False(order.HasChannelConflict);
        Assert.False(order.HasDhlConflict);
    }

    /// <summary>
    /// ikas cancelled an order DHL had returned — the return stood, marked or not. Without the parcel, ikas's cancel is
    /// what stands, with the reason ikas's cancel always gives: the table holds no cancelled order without one.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void DroppingAReturnedParcel_LeavesIkasCancel(bool marked)
    {
        var order = Web(marked);
        order.TakeDhlParcel(
            5,
            new DhlParcelState(Number, ShippedAt, null, DeliveredAt, CarrierStep.Returned, "Geri Geliyor"),
            Now
        );
        order.ApplyChannel(Channel(TrackedOrderStatus.Cancelled, changedAt: Now.AddHours(1)), Now.AddHours(1));
        Assert.Equal(TrackedOrderStatus.Returned, order.Status);

        order.DropDhlParcel(Now.AddHours(2));

        Assert.Equal(TrackedOrderStatus.Cancelled, order.Status);
        Assert.Null(order.CancelReasonId);
        Assert.Equal(SystemCancelReason.ChannelCancelled, order.CancelSystemReason);
        Assert.Equal(Now.AddHours(2), order.CancelledAt);
    }

    [Fact]
    public void DroppingWithoutAParcel_IsRefused()
    {
        var order = Typed();

        Assert.Equal(OrderTrackingErrors.DhlNoParcel, order.DropDhlParcel(Now).Error);
        Assert.Single(order.Events);
    }
}
