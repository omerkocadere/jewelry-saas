using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Tests.OrderTracking;

/// <summary>
/// Two owners, never crossing: the web shop rewrites what it owns and keeps the shop's own decisions; the shop edits only
/// what it owns on a web order.
/// </summary>
public class TrackedOrderTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 15, 9, 0, 0, TimeSpan.Zero);

    private static OrderLineDraft Draft(string lineId, string personalization = "N K C", string size = "50 cm") =>
        new(
            7,
            "p-1",
            "Aile Kolyesi ( 3 harfli )",
            "img-1",
            1,
            1859m,
            new LineAttributes(Personalization: personalization, Size: size),
            ExternalLineId: lineId
        );

    private static ChannelOrder Channel(
        TrackedOrderStatus status = TrackedOrderStatus.Open,
        string? tracking = null,
        OrderLineDraft[]? lines = null,
        DateTimeOffset? changedAt = null
    ) =>
        new(
            "o-1",
            "1001",
            Now.AddDays(-2),
            new OrderCustomer("Naz Çalışkan", "05377778899", "İstanbul", "Başakşehir", "Gül sk. 3"),
            lines is { Length: > 0 } ? lines : [Draft("l-1")],
            0m,
            1859m,
            OrderPaymentMethod.CardOnDelivery,
            null,
            null,
            1,
            status,
            new OrderShipment(tracking is null ? null : "DHL eCommerce", tracking, null, null, null),
            null,
            changedAt
        );

    /// <summary>A web order as the panel holds it, with its lines given database ids.</summary>
    private static TrackedOrder Imported()
    {
        var order = TrackedOrder.Import(1, Channel(), Now);
        var id = 1;
        foreach (var line in order.Lines)
            line.Id = id++;
        return order;
    }

    /// <summary>
    /// The web shop's same version, filed anew by the shop (a variant type moved to another column): the piece takes the
    /// new filing, and the history says nothing the web shop did not do.
    /// </summary>
    [Fact]
    public void TheSameVersionFiledAnew_ChangesThePiece_WithoutAStep()
    {
        var version = Now.AddDays(-1);
        var order = TrackedOrder.Import(1, Channel(changedAt: version), Now);

        Assert.True(order.ApplyChannel(Channel(changedAt: version, lines: [Draft("l-1", size: "60 cm")]), Now));
        Assert.Equal("60 cm", order.Lines.Single().Size);
        Assert.Equal([TrackedOrderEventKind.Created], order.Events.Select(e => e.Kind));
    }

    /// <summary>A newer version with the same change is the web shop's own, and says so.</summary>
    [Fact]
    public void ANewerVersion_RecordsTheWebShopsChange()
    {
        var order = TrackedOrder.Import(1, Channel(changedAt: Now.AddDays(-1)), Now);

        order.ApplyChannel(Channel(changedAt: Now, lines: [Draft("l-1", size: "60 cm")]), Now);

        Assert.Equal(
            [TrackedOrderEventKind.Created, TrackedOrderEventKind.ChannelUpdated],
            order.Events.Select(e => e.Kind)
        );
    }

    [Fact]
    public void AWebOrderUnchanged_IsNotRewritten()
    {
        var order = Imported();

        Assert.False(order.ApplyChannel(Channel(), Now));
        Assert.Single(order.Events);
    }

    /// <summary>
    /// The step the web shop's change leaves in the order's history says what it was about — the customer, the address, the
    /// amount — so a reader can tell three steps apart. Never the old values: a customer's earlier phone or address is
    /// not kept there.
    /// </summary>
    [Fact]
    public void TheWebShopsChange_IsRecordedByWhatItWasAbout_NeverByItsValues()
    {
        var order = Imported();

        order.ApplyChannel(
            Channel() with
            {
                Customer = new OrderCustomer("Naz Çalışkan", "05000000000", "Ankara", "Çankaya", "Yeni sk. 9"),
                Total = 1900m,
            },
            Now
        );

        var step = order.Events.Last();
        Assert.Equal(TrackedOrderEventKind.ChannelUpdated, step.Kind);
        Assert.Equal("Customer,Address,Amount", step.Detail);
        Assert.DoesNotContain("05377778899", step.Detail);
        Assert.DoesNotContain("Gül sk. 3", step.Detail);
    }

    /// <summary>A typed order, as the shop entered it from a chat.</summary>
    private static TrackedOrder Typed()
    {
        var order = TrackedOrder
            .Enter(
                2,
                Now,
                new OrderCustomer("Naz Çalışkan", "05377778899", "İstanbul", "Başakşehir", "Gül sk. 3"),
                new OrderTerms(null, false, null, null),
                OrderPaymentMethod.CardOnDelivery,
                50m,
                null,
                [Draft("l-1")],
                1,
                Now
            )
            .Value;
        foreach (var line in order.Lines)
            line.Id = 1;
        return order;
    }

    /// <summary>What the shop edits is recorded the way the web shop's changes are: by what it touched.</summary>
    [Fact]
    public void TheShopsEditOfTheTerms_NamesWhatItTouched()
    {
        var order = Imported();

        order.EditTerms(new OrderTerms(new DateOnly(2026, 10, 30), true, "Görsel atılacak", null), null, Now);

        Assert.Equal("ShipAfter,Urgent,Note", order.Events.Last().Detail);
        Assert.Equal(TrackedOrderEventKind.Edited, order.Events.Last().Kind);
    }

    /// <summary>Saving what is already there changes nothing, and the history does not say it did.</summary>
    [Fact]
    public void AnEditThatChangesNothing_LeavesNoStep()
    {
        var order = Imported();
        var steps = order.Events.Count;

        var edited = order.EditTerms(new OrderTerms(null, false, null, null), null, Now);

        Assert.True(edited.IsSuccess);
        Assert.Equal(steps, order.Events.Count);
    }

    [Fact]
    public void ATypedOrdersEdit_NamesTheCustomerAndTheAmount_NotTheValues()
    {
        var order = Typed();

        order.EditManual(
            new OrderCustomer("Naz Çalışkan", "05000000000", "İstanbul", "Başakşehir", "Gül sk. 3"),
            new OrderTerms(null, false, null, null),
            OrderPaymentMethod.CardOnDelivery,
            75m,
            null,
            [Draft("l-1")],
            [1],
            Now
        );

        var step = order.Events.Last();
        Assert.Equal(TrackedOrderEventKind.Edited, step.Kind);
        Assert.Equal("Customer,Amount", step.Detail);
        Assert.DoesNotContain("05377778899", step.Detail);
    }

    [Fact]
    public void ATypedOrdersSavedAsItWas_LeavesNoStep()
    {
        var order = Typed();
        var steps = order.Events.Count;

        order.EditManual(
            new OrderCustomer("Naz Çalışkan", "05377778899", "İstanbul", "Başakşehir", "Gül sk. 3"),
            new OrderTerms(null, false, null, null),
            OrderPaymentMethod.CardOnDelivery,
            50m,
            null,
            [Draft("l-1")],
            [1],
            Now
        );

        Assert.Equal(steps, order.Events.Count);
    }

    /// <summary>The carrier's parcel: a report that says what the order already says is not a step.</summary>
    [Fact]
    public void AParcelReportedAsItWas_LeavesNoStep()
    {
        var order = Typed();
        order.RecordShipment(new OrderShipment("DHL eCommerce", "815962074690", null, null, null), Now);
        var steps = order.Events.Count;

        order.RecordShipment(new OrderShipment("DHL eCommerce", "815962074690", null, null, null), Now);
        Assert.Equal(steps, order.Events.Count);

        order.RecordShipment(new OrderShipment("DHL eCommerce", "815962074690", null, null, Now), Now);
        Assert.Equal(steps + 1, order.Events.Count);
        Assert.Equal(TrackedOrderStatus.Delivered, order.Status);
    }

    /// <summary>"P18" is the punta of the 18th: the day a piece entered its stage is kept with it, and goes with it.</summary>
    [Fact]
    public void SettingAStage_StampsTheDay_AndClearingItClearsIt()
    {
        var order = Typed();
        var line = Assert.Single(order.Lines);

        order.SetLineStage(line.Id, 7, "P18", Now);
        Assert.Equal(Now, line.StageSetAt);

        order.SetLineStage(line.Id, null, null, Now.AddDays(1));
        Assert.Null(line.StageSetAt);
    }

    /// <summary>
    /// A parcel that came back and is sent again is a new order — two DHL shipments, two rows: the same customer and
    /// pieces, no stage yet, the money awaited by transfer, and a link to the order it came from.
    /// </summary>
    [Fact]
    public void AResend_CopiesTheReturnedOrder_IntoANewWhatsAppOrder()
    {
        var source = Typed();
        source.Id = 5;
        var piece = Assert.Single(source.Lines);
        source.SetLineStage(piece.Id, 7, "P18", Now);
        source.RecordShipment(new OrderShipment("DHL", "1", null, Now, null, Now.AddDays(3)), Now);

        var copy = TrackedOrder.ResendOf(source, 99, 3, Now.AddDays(4)).Value;

        Assert.Equal(99, copy.Number);
        Assert.Equal(OrderChannel.WhatsApp, copy.Channel);
        Assert.Equal(OrderKind.ResendAfterReturn, copy.Kind);
        Assert.Equal(5, copy.SourceOrderId);
        Assert.Equal(TrackedOrderStatus.Open, copy.Status);
        Assert.Equal(OrderPaymentMethod.BankTransfer, copy.PaymentMethod);
        Assert.Equal(OrderPaymentStatus.Awaiting, copy.PaymentStatus);
        Assert.Equal(source.CustomerName, copy.CustomerName);
        Assert.Equal(source.ShippingFee, copy.ShippingFee);
        Assert.Equal(3, copy.CustomerOrderCount);
        var copied = Assert.Single(copy.Lines);
        Assert.Equal(piece.Personalization, copied.Personalization);
        Assert.Equal(piece.ProductName, copied.ProductName);
        Assert.Null(copied.ProductionStageId);
        Assert.Equal(TrackedOrderStatus.Returned, source.Status);
    }

    [Fact]
    public void OnlyAReturnedOrder_IsResent() =>
        Assert.Equal(OrderTrackingErrors.NotReturned, TrackedOrder.ResendOf(Typed(), 99, 1, Now).Error);

    /// <summary>A repair follows a delivered order — its kind and its link come from that order, never from a form.</summary>
    [Fact]
    public void ARepair_FollowsADeliveredOrder_Only()
    {
        var source = Typed();
        source.Id = 5;
        Result<TrackedOrder> RepairOf(TrackedOrder of) =>
            TrackedOrder.Enter(
                99,
                Now,
                new OrderCustomer("Naz Çalışkan", "05377778899", "İstanbul", "Başakşehir", "Gül sk. 3"),
                new OrderTerms(null, false, "Kilidi kırık", null),
                null,
                0m,
                null,
                [Draft("l-1")],
                1,
                Now,
                repairOf: of
            );

        Assert.Equal(OrderTrackingErrors.NotDelivered, RepairOf(source).Error);

        source.RecordShipment(new OrderShipment("DHL", "1", null, Now, Now.AddDays(2), null), Now);
        var repair = RepairOf(source).Value;
        Assert.Equal(OrderKind.Repair, repair.Kind);
        Assert.Equal(5, repair.SourceOrderId);
    }

    /// <summary>
    /// "Havale bekleniyor", then "geldi": a WhatsApp order's payment changes in one step; saying it again changes
    /// nothing; a web order's payment is the web shop's.
    /// </summary>
    [Fact]
    public void APaymentChange_IsOneStep_AndAWebOrderRefusesIt()
    {
        var order = Typed();
        var steps = order.Events.Count;

        Assert.True(order.ChangePayment(OrderPaymentMethod.BankTransfer, OrderPaymentStatus.Awaiting, Now).IsSuccess);
        Assert.Equal(OrderPaymentStatus.Awaiting, order.PaymentStatus);
        Assert.Equal(steps + 1, order.Events.Count);
        Assert.Equal("Payment,PaymentStatus", order.Events.Last().Detail);

        order.ChangePayment(OrderPaymentMethod.BankTransfer, OrderPaymentStatus.Awaiting, Now);
        Assert.Equal(steps + 1, order.Events.Count);

        // "Geldi": the money came, the method did not change — the step says so.
        order.ChangePayment(OrderPaymentMethod.BankTransfer, OrderPaymentStatus.Received, Now);
        Assert.Equal("PaymentStatus", order.Events.Last().Detail);

        Assert.Equal(
            OrderTrackingErrors.ChannelOwned,
            Imported().ChangePayment(OrderPaymentMethod.BankTransfer, OrderPaymentStatus.Received, Now).Error
        );
    }

    /// <summary>The latest call decides whether the customer is to be called again: a later call without a day ends it.</summary>
    [Fact]
    public void TheLatestCall_DecidesTheCallBack()
    {
        var order = Typed();

        order.RecordCall("Havale yapacak", new DateOnly(2026, 10, 31), Now);
        Assert.Equal(new DateOnly(2026, 10, 31), order.CallBackOn);

        order.RecordCall("Havale geldi", null, Now.AddDays(1));
        Assert.Null(order.CallBackOn);
    }

    /// <summary>Ticked pieces move together, one step for the order; a piece not ticked stays where it is.</summary>
    [Fact]
    public void SetLinesStage_MovesOnlyTheNamedPieces_InOneStep()
    {
        var order = TrackedOrder
            .Enter(
                3,
                Now,
                new OrderCustomer("Ayşe", "05321112233", "İstanbul", "Avcılar", "Merkez mah."),
                new OrderTerms(null, false, null, null),
                null,
                0m,
                null,
                [Draft("a"), Draft("b")],
                1,
                Now
            )
            .Value;
        var (first, second) = (order.Lines.First(), order.Lines.Last());
        first.Id = 1;
        second.Id = 2;
        var steps = order.Events.Count;

        var moved = order.SetLinesStage([2], 7, "P18", Now);

        Assert.True(moved.IsSuccess);
        Assert.Equal(7, second.ProductionStageId);
        Assert.Null(first.ProductionStageId);
        Assert.Equal(steps + 1, order.Events.Count);
        Assert.Equal(TrackedOrderEventKind.StageChanged, order.Events.Last().Kind);
    }

    /// <summary>A typed order's parcel that came back is returned — not a production stage, and not delivered.</summary>
    [Fact]
    public void ATypedParcelThatCameBack_IsReturned()
    {
        var order = Typed();

        order.RecordShipment(new OrderShipment("DHL", "123", null, Now, null, Now.AddDays(3)), Now);

        Assert.Equal(TrackedOrderStatus.Returned, order.Status);
        Assert.Equal(Now.AddDays(3), order.ReturnedAt);
        Assert.Equal(TrackedOrderEventKind.ShipmentUpdated, order.Events.Last().Kind);
        Assert.Equal("Returned", order.Events.Last().Detail);
    }

    /// <summary>A customer ordering again changes the count on their earlier orders — and only that.</summary>
    [Fact]
    public void ACustomersNextOrder_IsRecordedAsTheCountAlone()
    {
        var order = Imported();

        order.ApplyChannel(Channel() with { CustomerOrderCount = 2 }, Now);

        Assert.Equal("Count", order.Events.Last().Detail);
    }

    /// <summary>The web shop's change never takes away what the shop decided: the stage, the punta mark, urgency, its note.</summary>
    [Fact]
    public void TheWebShopsChange_KeepsTheShopsDecisions()
    {
        var order = Imported();
        var line = Assert.Single(order.Lines);
        order.SetLineStage(line.Id, 4, "P18", Now);
        order.EditTerms(
            new OrderTerms(new DateOnly(2026, 10, 20), true, "Kargo öncesi görsel atılacak", null),
            null,
            Now
        );

        var changed = order.ApplyChannel(
            Channel(TrackedOrderStatus.Shipped, "815962074690", [Draft("l-1", size: "60 cm")]),
            Now
        );

        Assert.True(changed);
        Assert.Equal(TrackedOrderStatus.Shipped, order.Status);
        Assert.Equal("815962074690", order.TrackingNumber);
        Assert.Equal("60 cm", line.Size);
        Assert.Equal(4, line.ProductionStageId);
        Assert.True(order.IsUrgent);
        Assert.Equal(new DateOnly(2026, 10, 20), order.SpecialShipDate);
        Assert.Equal("Kargo öncesi görsel atılacak", order.Note);
    }

    [Fact]
    public void ALineTheWebShopRemoved_LeavesTheOrder()
    {
        var order = Imported();

        order.ApplyChannel(Channel(lines: [Draft("l-2", "A B")]), Now);

        Assert.Equal(["l-2"], order.Lines.Select(l => l.ExternalLineId));
    }

    [Fact]
    public void AWebOrdersCustomerAndPieces_AreTheWebShops()
    {
        var order = Imported();

        var edited = order.EditManual(
            new OrderCustomer("Başkası", "05000000000", "Ankara", "Çankaya", "x"),
            new OrderTerms(null, false, null, null),
            null,
            0m,
            null,
            [Draft("l-1")],
            [1],
            Now
        );

        Assert.Equal(OrderTrackingErrors.ChannelOwned, edited.Error);
        Assert.Equal(OrderTrackingErrors.ChannelOwned, order.Cancel(Now).Error);
    }

    /// <summary>
    /// The order keeps a key per place it is looked up by — customer, phone, numbers — and each piece one for what is
    /// written on it. The product's name is in none — "Altın Kaplama" is on nearly every piece.
    /// </summary>
    [Fact]
    public void AnOrderIsFound_ByItsLettersAndItsCustomer()
    {
        var order = TrackedOrder
            .Enter(
                12,
                Now,
                // Stored as the handlers store it, E.164 (AddressParser.NormalizePhone).
                new OrderCustomer("Ozan Unutkan", "+905321112233", "İstanbul", "Avcılar", "Merkez mah."),
                new OrderTerms(null, false, null, null),
                OrderPaymentMethod.BankTransfer,
                60m,
                null,
                [Draft("x", "N, K, C 6 numara kalp")],
                1,
                Now
            )
            .Value;

        var line = Assert.Single(order.Lines);
        Assert.Equal("nkc6numarakalp", line.SearchKey);
        Assert.Equal("ozanunutkan", order.CustomerSearchKey);
        Assert.Equal("905321112233|05321112233", order.PhoneSearchKey);
        Assert.Equal("12", order.NumberSearchKey);
        Assert.DoesNotContain(
            OrderSearchText.Compact("Aile Kolyesi"),
            string.Join('|', order.CustomerSearchKey, order.PhoneSearchKey, order.NumberSearchKey, line.SearchKey)
        );
        Assert.Equal(1859m + 60m, order.Total);
    }

    /// <summary>An edit keeps each line's production stage when it names the line it replaces.</summary>
    [Fact]
    public void EditingATypedOrder_KeepsTheStagesOfTheLinesItKeeps()
    {
        var order = TrackedOrder
            .Enter(
                12,
                Now,
                new OrderCustomer("Ayşe", "05321112233", "İstanbul", "Avcılar", "Merkez mah."),
                new OrderTerms(null, false, null, null),
                null,
                0m,
                null,
                [Draft("a"), Draft("b")],
                1,
                Now
            )
            .Value;
        var first = order.Lines.First();
        first.Id = 1;
        order.Lines.Last().Id = 2;
        order.SetLineStage(1, 4, "Sevke hazır", Now);

        var edited = order.EditManual(
            new OrderCustomer("Ayşe", "05321112233", "İstanbul", "Avcılar", "Yeni adres"),
            new OrderTerms(null, false, null, null),
            null,
            0m,
            null,
            [Draft("a", "A B nazar")],
            [1],
            Now
        );

        Assert.True(edited.IsSuccess);
        var kept = Assert.Single(order.Lines);
        Assert.Same(first, kept);
        Assert.Equal(4, kept.ProductionStageId);
        Assert.Equal("A B nazar", kept.Personalization);
        Assert.Equal("abnazar", kept.SearchKey);
        Assert.Equal("Yeni adres", order.AddressLine);
    }

    /// <summary>
    /// "Güncellendi" is on the piece the shop says changed, saved with its switch on — and it never goes: an edit with the
    /// switch off keeps it, and writes no second step.
    /// </summary>
    [Fact]
    public void APieceMarkedUpdated_StaysMarked_WhenEditedWithTheSwitchOff()
    {
        var order = TrackedOrder
            .Enter(
                12,
                Now,
                new OrderCustomer("Ayşe", "05321112233", "İstanbul", "Avcılar", "Merkez mah."),
                new OrderTerms(null, false, null, null),
                null,
                0m,
                null,
                [Draft("a"), Draft("b")],
                1,
                Now
            )
            .Value;
        var (first, second) = (order.Lines.First(), order.Lines.Last());
        first.Id = 1;
        second.Id = 2;
        OrderCustomer Customer() => new("Ayşe", "05321112233", "İstanbul", "Avcılar", "Merkez mah.");
        var terms = new OrderTerms(null, false, null, null);

        order.EditManual(
            Customer(),
            terms,
            null,
            0m,
            null,
            [Draft("a", "X Y") with { MarkUpdated = true }, Draft("b")],
            [1, 2],
            Now
        );

        Assert.Equal(Now, first.MarkedUpdatedAt);
        Assert.Null(second.MarkedUpdatedAt);
        Assert.Single(order.Events, e => e.Kind == TrackedOrderEventKind.PieceMarkedUpdated);

        order.EditManual(Customer(), terms, null, 0m, null, [Draft("a", "X Y Z"), Draft("b")], [1, 2], Now.AddDays(1));

        Assert.Equal(Now, first.MarkedUpdatedAt);
        Assert.Single(order.Events, e => e.Kind == TrackedOrderEventKind.PieceMarkedUpdated);
    }

    /// <summary>The parcel leaving and the address changing in one read: the timeline names both.</summary>
    [Fact]
    public void ANewStatus_DoesNotHideWhatElseTheWebShopChanged()
    {
        var order = Imported();

        order.ApplyChannel(
            Channel(TrackedOrderStatus.Shipped, "815962074690") with
            {
                Customer = Channel().Customer with { AddressLine = "Yeni Mah. 5" },
            },
            Now
        );

        Assert.Equal(
            [(TrackedOrderEventKind.ShipmentUpdated, "Shipped"), (TrackedOrderEventKind.ChannelUpdated, "Address")],
            order.Events.Skip(1).Select(e => (e.Kind, e.Detail))
        );
    }

    /// <summary>
    /// A cancelled order's pieces are not made any more, and a parcel that has left is past production: one piece is
    /// refused as the list's ticked ones are.
    /// </summary>
    [Theory]
    [InlineData(TrackedOrderStatus.Cancelled)]
    [InlineData(TrackedOrderStatus.Shipped)]
    public void OnlyAnOpenOrder_TakesAStage(TrackedOrderStatus status)
    {
        var order = Imported();
        order.ApplyChannel(Channel(status, null, [Draft("l-1")]), Now);
        var line = Assert.Single(order.Lines);

        var set = order.SetLineStage(line.Id, 4, "P18", Now);

        Assert.Equal(OrderTrackingErrors.NotOpen, set.Error);
        Assert.Null(line.ProductionStageId);
    }

    /// <summary>A customer's note longer than its column is clipped, never a failed sync.</summary>
    [Fact]
    public void TextLongerThanItsColumn_IsClipped()
    {
        var long_ = new string('x', TrackedOrder.NoteMaxLength + 50);
        var order = TrackedOrder.Import(1, Channel() with { CustomerNote = long_ }, Now);

        Assert.Equal(TrackedOrder.NoteMaxLength, order.CustomerNote!.Length);
    }
}
