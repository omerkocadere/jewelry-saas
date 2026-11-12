using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.OrderTracking;
using KuyumSmart.Tests.TestSupport;

namespace KuyumSmart.Tests.OrderTracking;

/// <summary>
/// Two owners, never crossing: the web shop rewrites what it owns and keeps the tenant's own decisions; the tenant edits only
/// what it owns on a web order.
/// </summary>
public class TrackedOrderTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 15, 9, 0, 0, TimeSpan.Zero);

    /// <summary>The tenant's reason a cancel here is made with: the domain reads only its id and its words.</summary>
    private static readonly OrderCancelReason Reason = TestChoices.Reason();

    private static OrderLineDraft Draft(string lineId, string personalization = "N K C", string size = "50 cm") =>
        new(
            7,
            "p-1",
            "Aile Kolyesi ( 3 harfli )",
            "img-1",
            1,
            1859m,
            new LineAttributes(personalization, [new LineChoice(LineField.Size, "Zincir Uzunluğu", size)]),
            ExternalLineId: lineId
        );

    private static readonly LineChoice FirstCharm = new(LineField.Figure, "1. CHARM", "NAZAR");
    private static readonly LineChoice SecondCharm = new(LineField.Figure, "2. CHARM", "KALP");
    private static readonly LineChoice Length = new(LineField.Size, "Zincir Uzunluğu", "60  cm");

    /// <summary>The web shop's charm necklace, sold with a first and a second charm.</summary>
    private static OrderLineDraft Necklace(params LineChoice[] choices) =>
        new(
            9,
            "p-9",
            "Çok Charmlı Eş Kolyesi",
            "img-9",
            1,
            1559m,
            new LineAttributes(Choices: choices),
            ExternalLineId: "l-1"
        );

    private static ChannelOrder Channel(
        TrackedOrderStatus status = TrackedOrderStatus.Open,
        string? tracking = null,
        OrderLineDraft[]? lines = null,
        DateTimeOffset? changedAt = null,
        OrderShipment? shipment = null,
        string address = "Gül sk. 3"
    ) =>
        new(
            "o-1",
            "1001",
            Now.AddDays(-2),
            new OrderCustomer("Naz Çalışkan", "05377778899", "İstanbul", "Başakşehir", address),
            lines is { Length: > 0 } ? lines : [Draft("l-1")],
            0m,
            1859m,
            OrderPaymentMethod.CardOnDelivery,
            null,
            null,
            1,
            status,
            shipment ?? new OrderShipment(tracking is null ? null : "DHL eCommerce", tracking, null, null, null),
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

    /// <summary>A web order the tenant has marked "Güncellendi" — the panel's from then on.</summary>
    private static TrackedOrder Marked()
    {
        var order = Imported();
        order.SetMarkedUpdated(true, Now);
        return order;
    }

    /// <summary>
    /// The "Güncelle" form saved on <see cref="Imported"/>'s order — its own values unless one is given, so a call with no
    /// arguments but the order changes nothing.
    /// </summary>
    private static Result EditWeb(
        TrackedOrder order,
        string address = "Gül sk. 3",
        decimal? total = null,
        bool markUpdated = false
    ) =>
        order.Edit(
            new OrderCustomer("Naz Çalışkan", "05377778899", "İstanbul", "Başakşehir", address),
            new OrderTerms(null, false, null, null),
            OrderPaymentMethod.CardOnDelivery,
            0m,
            null,
            [Draft("l-1")],
            [1],
            Now,
            paymentStatus: null,
            orderedAt: null,
            total,
            markUpdated
        );

    /// <summary>
    /// The web shop's same version, filed anew by the tenant (a variant type moved to another column): the piece takes the
    /// new filing, and the history says nothing the web shop did not do.
    /// </summary>
    [Fact]
    public void TheSameVersionFiledAnew_ChangesThePiece_WithoutAStep()
    {
        var version = Now.AddDays(-1);
        var order = TrackedOrder.Import(1, Channel(changedAt: version), Now);

        Assert.True(order.ApplyChannel(Channel(changedAt: version, lines: [Draft("l-1", size: "60 cm")]), Now));
        Assert.Equal(["60 cm"], order.Lines.Single().ValuesOf(LineField.Size));
        Assert.Equal([TrackedOrderEventKind.Created], order.Events.Select(e => e.Kind));
    }

    /// <summary>Two charms are two figures, each under its own option, in the order they came, and a size one more row.</summary>
    [Fact]
    public void ALine_HoldsEachChoiceAsARow()
    {
        var line = TrackedOrder
            .Import(1, Channel(lines: [Necklace(FirstCharm, SecondCharm, Length)]), Now)
            .Lines.Single();

        Assert.Equal([0, 1, 2], line.Choices.Select(c => c.Position));
        Assert.Equal("60 cm", line.Choices.Single(c => c.Field == LineField.Size).Value);
        Assert.Equal(["NAZAR", "KALP"], line.ValuesOf(LineField.Figure));
    }

    /// <summary>The sync's re-read of an unchanged piece keeps its rows as they are: nothing to write.</summary>
    [Fact]
    public void ApplyingTheSameChoices_ChangesNoRow()
    {
        var order = TrackedOrder.Import(1, Channel(lines: [Necklace(FirstCharm, SecondCharm, Length)]), Now);
        var line = order.Lines.Single();
        var rows = line.Choices.ToList();

        order.ApplyChannel(Channel(lines: [Necklace(FirstCharm, SecondCharm, Length)]), Now);

        Assert.Equal(rows.Count, line.Choices.Count);
        for (var position = 0; position < rows.Count; position++)
        {
            Assert.Same(rows[position], line.Choices[position]);
            Assert.Equal(position, rows[position].Position);
        }
    }

    /// <summary>
    /// A changed piece keeps the rows that stay, the size sent with ikas's double space among them, drops the second charm,
    /// adds the chain, and every row takes its place in the new order.
    /// </summary>
    [Fact]
    public void ApplyingOtherChoices_KeepsWhatStays_AndReplacesTheRest()
    {
        var order = TrackedOrder.Import(1, Channel(lines: [Necklace(FirstCharm, SecondCharm, Length)]), Now);
        var line = order.Lines.Single();
        var nazar = line.Choices.Single(c => c.Value == "NAZAR");
        var size = line.Choices.Single(c => c.Field == LineField.Size);

        order.ApplyChannel(
            Channel(
                lines: [Necklace(Length, FirstCharm, new LineChoice(LineField.ChainType, "Zincir Çeşidi", "Forse"))]
            ),
            Now
        );

        Assert.Equal(3, line.Choices.Count);
        Assert.Same(size, line.Choices.Single(c => c.Field == LineField.Size));
        Assert.Same(nazar, line.Choices.Single(c => c.Value == "NAZAR"));
        Assert.DoesNotContain(line.Choices, c => c.Value == "KALP");
        var forse = line.Choices.Single(c => c.Field == LineField.ChainType);
        Assert.Equal((0, 1, 2), (size.Position, nazar.Position, forse.Position));
    }

    /// <summary>A box left blank is no choice made.</summary>
    [Fact]
    public void ABlankChoice_IsNoRow()
    {
        var blank = new LineChoice(LineField.Figure, "2. CHARM", "  ");

        var line = TrackedOrder.Import(1, Channel(lines: [Necklace(FirstCharm, blank)]), Now).Lines.Single();

        Assert.Equal(["NAZAR"], line.Choices.Select(c => c.Value));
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

    /// <summary>A typed order, as the tenant entered it from a chat.</summary>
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

    /// <summary>What the tenant edits is recorded the way the web shop's changes are: by what it touched.</summary>
    [Fact]
    public void TheTenantsEditOfTheTerms_NamesWhatItTouched()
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

        order.Edit(
            new OrderCustomer("Naz Çalışkan", "05000000000", "İstanbul", "Başakşehir", "Gül sk. 3"),
            new OrderTerms(null, false, null, null),
            OrderPaymentMethod.CardOnDelivery,
            75m,
            null,
            [Draft("l-1")],
            [1],
            Now,
            paymentStatus: null,
            orderedAt: null,
            total: null,
            markUpdated: false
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

        order.Edit(
            new OrderCustomer("Naz Çalışkan", "05377778899", "İstanbul", "Başakşehir", "Gül sk. 3"),
            new OrderTerms(null, false, null, null),
            OrderPaymentMethod.CardOnDelivery,
            50m,
            null,
            [Draft("l-1")],
            [1],
            Now,
            paymentStatus: null,
            orderedAt: null,
            total: null,
            markUpdated: false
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
    /// "Havale bekleniyor", then "geldi": an order's payment changes in one step; saying it again changes nothing.
    /// </summary>
    [Fact]
    public void APaymentChange_IsOneStep()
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
    }

    /// <summary>
    /// The order has one call-back day. A call sets it ("Tekrar ara"), closes it ("Aradım, iş bitti") or leaves it as it
    /// is ("Aynı kalsın"): the call is a row of the log either way, and only a day that changes is a step.
    /// </summary>
    [Fact]
    public void ACall_SetsTheCallBack_AndTheNextCallClosesIt()
    {
        var order = Typed();
        var steps = order.Events.Count;

        Assert.True(order.RecordCall("Havale yapacak", CallBackChoice.Set, new DateOnly(2026, 10, 31), Now).IsSuccess);
        Assert.Equal(new DateOnly(2026, 10, 31), order.CallBackOn);
        // The call, then the day it named — the day's detail is culture-free.
        Assert.Equal(steps + 2, order.Events.Count);
        var set = order.Events.Last();
        Assert.Equal(TrackedOrderEventKind.CallBackSet, set.Kind);
        Assert.Equal("2026-10-31", set.Detail);

        steps = order.Events.Count;
        Assert.True(order.RecordCall("Havale geldi", CallBackChoice.Done, null, Now.AddDays(1)).IsSuccess);
        Assert.Null(order.CallBackOn);
        // Closing by a call is no step of its own: the call's is enough.
        Assert.Equal(steps + 1, order.Events.Count);
        Assert.Equal(TrackedOrderEventKind.Called, order.Events.Last().Kind);
        Assert.Equal(2, order.Calls.Count);
    }

    /// <summary>"Aynı kalsın": a second call adds its own note and leaves the one day where it is — no day typed twice.</summary>
    [Fact]
    public void AKeptCallBack_StaysWhenAnotherCallOnlyAddsANote()
    {
        var order = Typed();
        order.RecordCall("Açmadı", CallBackChoice.Set, new DateOnly(2026, 10, 31), Now);
        var steps = order.Events.Count;

        Assert.True(
            order.RecordCall("Tekrar denedim, yine açmadı", CallBackChoice.Keep, null, Now.AddHours(1)).IsSuccess
        );

        Assert.Equal(new DateOnly(2026, 10, 31), order.CallBackOn);
        Assert.Equal(steps + 1, order.Events.Count);
        Assert.Equal(TrackedOrderEventKind.Called, order.Events.Last().Kind);
        Assert.Equal(2, order.Calls.Count);
    }

    /// <summary>One plan, set in place: a new day replaces the old, and the same day again is no step.</summary>
    [Fact]
    public void SetCallBack_MovesTheDayInPlace_AndTheSameDayAgainRecordsNothing()
    {
        var order = Typed();

        order.SetCallBack(new DateOnly(2026, 10, 31), null, Now);
        order.SetCallBack(new DateOnly(2026, 11, 2), null, Now.AddHours(1));
        Assert.Equal(new DateOnly(2026, 11, 2), order.CallBackOn);
        var steps = order.Events.Count;

        order.SetCallBack(new DateOnly(2026, 11, 2), null, Now.AddHours(2));
        order.RecordCall("Aynı gün", CallBackChoice.Set, new DateOnly(2026, 11, 2), Now.AddHours(3));

        // Only the call is a step: its day was the day it already held.
        Assert.Equal(steps + 1, order.Events.Count);
        Assert.Equal(
            ["2026-10-31", "2026-11-02"],
            order.Events.Where(e => e.Kind == TrackedOrderEventKind.CallBackSet).Select(e => e.Detail)
        );
    }

    /// <summary>
    /// The day is set with a line on why. It is the day's: written again it replaces the old one (a blank one clears it),
    /// and the step carries it, so the timeline says why each day was set. Nothing written twice is no step.
    /// </summary>
    [Fact]
    public void ACallBackNote_IsSetWithTheDay_AndReplacedWithIt()
    {
        var order = Typed();
        var day = new DateOnly(2026, 10, 31);

        order.SetCallBack(day, "  Maaş yatınca arayın  ", Now);
        Assert.Equal("Maaş yatınca arayın", order.CallBackNote);
        Assert.Equal("2026-10-31 Maaş yatınca arayın", order.Events.Last().Detail);
        var steps = order.Events.Count;

        // The same day and the same words: nothing changed.
        order.SetCallBack(day, "Maaş yatınca arayın", Now.AddHours(1));
        Assert.Equal(steps, order.Events.Count);

        // Only the words changed: the plan was set again, and the step says to what.
        order.SetCallBack(day, "Kargo gelince arayın", Now.AddHours(2));
        Assert.Equal("Kargo gelince arayın", order.CallBackNote);
        Assert.Equal(steps + 1, order.Events.Count);
        Assert.Equal("2026-10-31 Kargo gelince arayın", order.Events.Last().Detail);

        // Moved with no words: the old ones go with the old day.
        order.SetCallBack(new DateOnly(2026, 11, 2), "   ", Now.AddHours(3));
        Assert.Null(order.CallBackNote);
        Assert.Equal("2026-11-02", order.Events.Last().Detail);
    }

    [Fact]
    public void ACallBackNote_IsClippedToItsLimit_SoItsStepIsNeverCut()
    {
        var order = Typed();

        order.SetCallBack(new DateOnly(2026, 10, 31), new string('a', TrackedOrder.CallBackNoteMaxLength + 50), Now);

        Assert.Equal(TrackedOrder.CallBackNoteMaxLength, order.CallBackNote!.Length);
        Assert.Equal($"2026-10-31 {order.CallBackNote}", order.Events.Last().Detail);
    }

    /// <summary>The note goes with the day: a call that closes the plan or the tenant giving it up takes both.</summary>
    [Fact]
    public void TheNote_GoesWhenTheCallBackDoes_AndStaysWhenACallOnlyMovesIt()
    {
        var order = Typed();
        order.SetCallBack(new DateOnly(2026, 10, 31), "Kargo gelince arayın", Now);

        // "Başka güne al" from a call window: the plan survives the move, and so do its words.
        order.RecordCall("Henüz gelmemiş", CallBackChoice.Set, new DateOnly(2026, 11, 3), Now.AddHours(1));
        Assert.Equal(new DateOnly(2026, 11, 3), order.CallBackOn);
        Assert.Equal("Kargo gelince arayın", order.CallBackNote);

        order.RecordCall("Konuştum", CallBackChoice.Keep, null, Now.AddHours(2));
        Assert.Equal("Kargo gelince arayın", order.CallBackNote);

        order.RecordCall("Geldi, hallettik", CallBackChoice.Done, null, Now.AddHours(3));
        Assert.Null(order.CallBackOn);
        Assert.Null(order.CallBackNote);

        order.SetCallBack(new DateOnly(2026, 11, 9), "Tekrar sor", Now.AddHours(4));
        order.CancelCallBack(Now.AddHours(5));
        Assert.Null(order.CallBackOn);
        Assert.Null(order.CallBackNote);
    }

    /// <summary>A call that sets a day without one, or leaves it as it is with nothing said, is refused and records nothing.</summary>
    [Fact]
    public void ACall_ThatNamesNoDayToSet_OrSaysNothingToKeep_IsRefused()
    {
        var order = Typed();
        var steps = order.Events.Count;

        Assert.Equal(
            OrderTrackingErrors.CallBackDayMissing,
            order.RecordCall("Arayacağız", CallBackChoice.Set, null, Now).Error
        );
        Assert.Equal(OrderTrackingErrors.CallEmpty, order.RecordCall("  ", CallBackChoice.Keep, null, Now).Error);

        Assert.Empty(order.Calls);
        Assert.Equal(steps, order.Events.Count);
        // "Aradım, iş bitti" needs nothing said: that the tenant called is the row.
        Assert.True(order.RecordCall(null, CallBackChoice.Done, null, Now).IsSuccess);
        Assert.Single(order.Calls);
    }

    /// <summary>
    /// The tenant can give up a call-back without logging a call: the day goes, the step says so, and the calls already
    /// logged stay — they are what was said.
    /// </summary>
    [Fact]
    public void CancellingTheCallBack_EndsIt_AndKeepsTheCalls()
    {
        var order = Typed();
        order.RecordCall("Havale yapacak", CallBackChoice.Set, new DateOnly(2026, 10, 31), Now);
        var steps = order.Events.Count;

        order.CancelCallBack(Now.AddDays(1));

        Assert.Null(order.CallBackOn);
        Assert.Equal(steps + 1, order.Events.Count);
        Assert.Equal(TrackedOrderEventKind.CallBackCancelled, order.Events.Last().Kind);
        Assert.Equal("Havale yapacak", Assert.Single(order.Calls).Note);
    }

    /// <summary>
    /// A call logged by mistake is taken out whole: the row and the step that repeated its note go, so what was written is
    /// gone from the order; a step saying a call was deleted — without the note — takes their place, and the other calls
    /// and the order's call-back day are untouched.
    /// </summary>
    [Fact]
    public void DeletingACall_TakesTheRowAndItsNoteOut_AndLeavesAStepWithoutIt()
    {
        var order = Typed();
        order.RecordCall("Yanlış müşterinin bilgisi", CallBackChoice.Set, new DateOnly(2026, 10, 31), Now);
        order.RecordCall("Havale geldi", CallBackChoice.Keep, null, Now.AddHours(1));
        var wrong = order.Calls.First();

        Assert.True(order.DeleteCall(wrong, Now.AddHours(2)).IsSuccess);

        Assert.Equal("Havale geldi", Assert.Single(order.Calls).Note);
        Assert.DoesNotContain(order.Events, e => e.Detail == "Yanlış müşterinin bilgisi");
        Assert.Contains(order.Events, e => e.Kind == TrackedOrderEventKind.Called && e.Detail == "Havale geldi");
        var step = order.Events.Last();
        Assert.Equal(TrackedOrderEventKind.CallDeleted, step.Kind);
        Assert.Null(step.Detail);
        Assert.Equal(new DateOnly(2026, 10, 31), order.CallBackOn);
    }

    [Fact]
    public void DeletingACallThatIsNotOnTheOrder_IsRefused_AndRecordsNothing()
    {
        var order = Typed();
        var other = Typed();
        other.RecordCall("Başka siparişin", CallBackChoice.Done, null, Now);
        var steps = order.Events.Count;

        Assert.Equal(OrderTrackingErrors.CallNotFound, order.DeleteCall(other.Calls.Single(), Now).Error);
        Assert.Equal(steps, order.Events.Count);
    }

    /// <summary>A click that changes nothing records nothing: no call-back, no step.</summary>
    [Fact]
    public void CancellingNoCallBack_RecordsNothing()
    {
        var order = Typed();
        var steps = order.Events.Count;

        order.CancelCallBack(Now);
        Assert.Equal(steps, order.Events.Count);

        order.RecordCall("Konuştuk", CallBackChoice.Done, null, Now);
        steps = order.Events.Count;
        order.CancelCallBack(Now.AddDays(1));
        Assert.Equal(steps, order.Events.Count);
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

    /// <summary>The web shop's change never takes away what the tenant decided: the stage, the punta mark, urgency, its note.</summary>
    [Fact]
    public void TheWebShopsChange_KeepsTheTenantsDecisions()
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
        Assert.Equal(["60 cm"], line.ValuesOf(LineField.Size));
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

    /// <summary>
    /// A web order edited in the form: what the tenant typed is kept, the total as the tenant gave it — a web order's
    /// is the web shop's figure, never its pieces summed — and the change marks it, the switch notwithstanding.
    /// </summary>
    [Fact]
    public void AWebOrderEditedInTheForm_IsMarked_AndTakesTheTotalAsGiven()
    {
        var order = Imported();

        var edited = EditWeb(order, address: "Yeni adres", total: 1376.55m, markUpdated: false);

        Assert.True(edited.IsSuccess);
        Assert.Equal(1376.55m, order.Total);
        Assert.Equal(Now, order.MarkedUpdatedAt);
        Assert.Equal("Yeni adres", order.AddressLine);
        Assert.Equal(
            [
                (TrackedOrderEventKind.Edited, "Address,Amount"),
                (TrackedOrderEventKind.OrderMarkedUpdated, (string?)null),
            ],
            order.Events.Skip(1).Select(e => (e.Kind, e.Detail))
        );
    }

    /// <summary>A web order's total left out of the form stays what it was.</summary>
    [Fact]
    public void AWebOrderEditedWithNoTotal_KeepsItsTotal()
    {
        var order = Imported();

        EditWeb(order, address: "Yeni adres", total: null);

        Assert.Equal(1859m, order.Total);
    }

    /// <summary>
    /// A web order's piece price set right in the form — its box is there on a web order as on any other: the piece keeps
    /// it and the order is marked, the price being the web shop's to rewrite otherwise. The total stays as typed: the web
    /// shop's figure carries a discount no piece price does, so the pieces are never summed into it.
    /// </summary>
    [Fact]
    public void AWebOrdersPiecePriceSetRight_IsKept_MarksTheOrder_AndLeavesTheTotal()
    {
        var order = Imported();

        var edited = order.Edit(
            new OrderCustomer("Naz Çalışkan", "05377778899", "İstanbul", "Başakşehir", "Gül sk. 3"),
            new OrderTerms(null, false, null, null),
            OrderPaymentMethod.CardOnDelivery,
            0m,
            null,
            [Draft("l-1") with { UnitPrice = 1500m }],
            [1],
            Now,
            paymentStatus: null,
            orderedAt: null,
            total: null,
            markUpdated: false
        );

        Assert.True(edited.IsSuccess);
        Assert.Equal(1500m, order.Lines.Single().UnitPrice);
        Assert.Equal(1859m, order.Total);
        Assert.Equal(Now, order.MarkedUpdatedAt);
        Assert.Equal(
            [(TrackedOrderEventKind.Edited, "Pieces"), (TrackedOrderEventKind.OrderMarkedUpdated, (string?)null)],
            order.Events.Skip(1).Select(e => (e.Kind, e.Detail))
        );
    }

    /// <summary>
    /// Saving a marked web order as it is, with the switch off, hands it back to ikas: the next sync rewrites it again.
    /// </summary>
    [Fact]
    public void AWebOrderSavedWithNoChange_AndTheSwitchOff_IsHandedBackToIkas()
    {
        var order = Marked();

        Assert.True(EditWeb(order, markUpdated: false).IsSuccess);

        Assert.Null(order.MarkedUpdatedAt);
        Assert.Equal(TrackedOrderEventKind.OrderUnmarkedUpdated, order.Events.Last().Kind);
    }

    /// <summary>
    /// A save that changes a marked web order cannot unmark it: the next sync would silently take the change back.
    /// </summary>
    [Fact]
    public void AWebOrderChangedBySave_StaysMarked_WhateverTheSwitch()
    {
        var order = Marked();

        EditWeb(order, address: "Yeni adres", markUpdated: false);

        Assert.Equal(Now, order.MarkedUpdatedAt);
    }

    /// <summary>A WhatsApp order is the panel's whole: its mark is only what the switch says.</summary>
    [Fact]
    public void AWhatsAppOrdersEdit_MarksOnlyByTheSwitch()
    {
        var order = Typed();
        Result Save(string address, bool markUpdated) =>
            order.Edit(
                new OrderCustomer("Naz Çalışkan", "05377778899", "İstanbul", "Başakşehir", address),
                new OrderTerms(null, false, null, null),
                OrderPaymentMethod.CardOnDelivery,
                50m,
                null,
                [Draft("l-1")],
                [1],
                Now,
                paymentStatus: null,
                orderedAt: null,
                total: 1m, // ignored: a WhatsApp order's total is its pieces and shipping
                markUpdated
            );

        Assert.True(Save("Yeni adres", markUpdated: false).IsSuccess);
        Assert.Null(order.MarkedUpdatedAt);
        Assert.Equal(1859m + 50m, order.Total);

        Save("Yeni adres", markUpdated: true);
        Assert.Equal(Now, order.MarkedUpdatedAt);

        Save("Başka adres", markUpdated: false);
        Assert.Null(order.MarkedUpdatedAt);
    }

    /// <summary>
    /// The drawer's payment boxes and the "Kargo bilgisi" dialog open to a web order, and a change there marks it; a
    /// WhatsApp order is not marked by them, and a save that changes nothing marks nothing.
    /// </summary>
    [Fact]
    public void APaymentOrParcelChangedByHand_MarksAWebOrder_NotAWhatsAppOne()
    {
        var paid = Imported();
        Assert.True(paid.ChangePayment(OrderPaymentMethod.BankTransfer, OrderPaymentStatus.Received, Now).IsSuccess);
        Assert.Equal(Now, paid.MarkedUpdatedAt);

        var typed = Typed();
        typed.ChangePayment(OrderPaymentMethod.BankTransfer, OrderPaymentStatus.Received, Now);
        Assert.Null(typed.MarkedUpdatedAt);

        var same = Imported();
        Assert.True(same.ChangePayment(OrderPaymentMethod.CardOnDelivery, null, Now).IsSuccess);
        Assert.Null(same.MarkedUpdatedAt);

        var shipped = Imported();
        Assert.True(shipped.RecordShipment(new OrderShipment("Aras", "123", null, Now, null), Now).IsSuccess);
        Assert.Equal(Now, shipped.MarkedUpdatedAt);
        Assert.Equal(TrackedOrderStatus.Shipped, shipped.Status);

        var unshipped = Imported();
        Assert.True(unshipped.RecordShipment(new OrderShipment(null, null, null, null, null), Now).IsSuccess);
        Assert.Null(unshipped.MarkedUpdatedAt);
    }

    /// <summary>
    /// ikas no longer rewrites a marked web order — the address the tenant typed stays — but a parcel field the panel left
    /// empty is filled; one the panel holds is never replaced.
    /// </summary>
    [Fact]
    public void AMarkedWebOrder_KeepsThePanelsData_AndTakesOnlyAnEmptyParcelField()
    {
        var order = Imported();
        EditWeb(order, address: "Yeni adres", total: 1500m);

        var changed = order.ApplyChannel(
            Channel(
                address: "Eski adres",
                shipment: new OrderShipment("Yurtiçi", "999", "link", Now, null),
                changedAt: Now
            ) with
            {
                Total = 1859m,
            },
            Now
        );

        Assert.True(changed);
        Assert.Equal("Yeni adres", order.AddressLine);
        Assert.Equal(1500m, order.Total);
        Assert.Equal("999", order.TrackingNumber);
        Assert.Equal("Yurtiçi", order.Carrier);
        Assert.Equal(TrackedOrderStatus.Shipped, order.Status);
        Assert.Equal(
            (TrackedOrderEventKind.ShipmentUpdated, "Shipped"),
            (order.Events.Last().Kind, order.Events.Last().Detail)
        );

        var typedParcel = Imported();
        typedParcel.RecordShipment(new OrderShipment("Aras", "123", null, null, null), Now);
        typedParcel.ApplyChannel(
            Channel(shipment: new OrderShipment("Yurtiçi", "999", "link", Now, null), changedAt: Now),
            Now
        );

        Assert.Equal("Aras", typedParcel.Carrier);
        Assert.Equal("123", typedParcel.TrackingNumber);
        Assert.Null(typedParcel.TrackingLink); // ikas's link follows ikas's parcel, not the one the tenant typed
        Assert.Equal(Now, typedParcel.ShippedAt);
    }

    /// <summary>
    /// ikas's tracking link fills a marked order's empty one only when it follows the parcel the panel holds: the same
    /// tracking number, or none yet.
    /// </summary>
    [Fact]
    public void AMarkedWebOrder_TakesIkasLink_OnlyForTheSameParcel()
    {
        var same = Imported();
        same.RecordShipment(new OrderShipment("Aras", "123", null, null, null), Now);
        same.ApplyChannel(Channel(shipment: new OrderShipment(null, "123", "link", null, null), changedAt: Now), Now);
        Assert.Equal("link", same.TrackingLink);

        var none = Marked();
        none.ApplyChannel(Channel(shipment: new OrderShipment(null, "999", "link", null, null), changedAt: Now), Now);
        Assert.Equal(("999", "link"), (none.TrackingNumber, none.TrackingLink));
    }

    /// <summary>
    /// Whether the money came is the tenant's own record, which the sync never writes: setting it marks no web order.
    /// The payment method is the web shop's, and changing it does.
    /// </summary>
    [Fact]
    public void APaymentStatus_MarksNoWebOrder_AndAPaymentMethodDoes()
    {
        var order = Imported();

        Assert.True(order.ChangePayment(order.PaymentMethod, OrderPaymentStatus.Received, Now).IsSuccess);
        Assert.Equal(OrderPaymentStatus.Received, order.PaymentStatus);
        Assert.Equal("PaymentStatus", order.Events.Last().Detail);
        Assert.Null(order.MarkedUpdatedAt);

        Assert.True(order.ChangePayment(OrderPaymentMethod.BankTransfer, OrderPaymentStatus.Received, Now).IsSuccess);
        Assert.Equal(Now, order.MarkedUpdatedAt);
    }

    /// <summary>
    /// ikas's facts about the order the tenant never edits — its number in the web shop, the customer's order count — stay
    /// current on a marked order.
    /// </summary>
    [Fact]
    public void AMarkedWebOrder_StillTakesIkasNumberAndCount()
    {
        var order = Marked();

        Assert.True(
            order.ApplyChannel(
                Channel(changedAt: Now, address: "ikas adres") with
                {
                    ExternalOrderNumber = "1002",
                    CustomerOrderCount = 7,
                },
                Now
            )
        );

        Assert.Equal(("1002", 7), (order.ExternalOrderNumber, order.CustomerOrderCount));
        Assert.Equal("Gül sk. 3", order.AddressLine);
        Assert.Equal("Order,Count", order.Events.Last().Detail);
    }

    /// <summary>
    /// "Kargo bilgisi" saved as it was on a web order changes nothing: ikas's status, which may have no day behind it
    /// ("Delivered" with no delivery day), stays, and the order is not marked.
    /// </summary>
    [Fact]
    public void AParcelSavedUnchanged_OnAWebOrder_KeepsIkasStatus_AndMarksNothing()
    {
        var order = TrackedOrder.Import(
            1,
            Channel(TrackedOrderStatus.Delivered, shipment: new OrderShipment("DHL", "123", "link", null, null)),
            Now
        );
        var steps = order.Events.Count;

        Assert.True(order.RecordShipment(new OrderShipment("DHL", "123", "link", null, null), Now).IsSuccess);

        Assert.Equal(TrackedOrderStatus.Delivered, order.Status);
        Assert.Equal("link", order.TrackingLink);
        Assert.Null(order.MarkedUpdatedAt);
        Assert.Equal(steps, order.Events.Count);
    }

    /// <summary>
    /// A status ikas reports with no day behind it is a floor for the tenant's parcel edits: a carrier set right keeps
    /// a dateless "Delivered", and a later day still moves the order on.
    /// </summary>
    [Fact]
    public void AParcelChangedOnADatelessIkasStatus_KeepsThatStatus()
    {
        var order = TrackedOrder.Import(
            1,
            Channel(TrackedOrderStatus.Delivered, shipment: new OrderShipment("DHL", "123", null, null, null)),
            Now
        );

        Assert.True(order.RecordShipment(new OrderShipment("Aras", "123", null, null, null), Now).IsSuccess);
        Assert.Equal(TrackedOrderStatus.Delivered, order.Status);
        Assert.Equal(Now, order.MarkedUpdatedAt);

        order.RecordShipment(new OrderShipment("Aras", "123", null, null, null, Now.AddDays(2)), Now);
        Assert.Equal(TrackedOrderStatus.Returned, order.Status);
    }

    /// <summary>
    /// "Kargo bilgisini kaldır": every field of the parcel emptied puts a typed order back where it stood before the
    /// parcel — open — and the timeline says so; the same save again changes nothing.
    /// </summary>
    [Fact]
    public void ATakenOutParcel_PutsATypedOrderBackToOpen()
    {
        var order = Typed();
        Assert.True(order.RecordShipment(new OrderShipment("DHL", "123", null, Now, null), Now).IsSuccess);
        Assert.Equal(TrackedOrderStatus.Shipped, order.Status);

        var none = new OrderShipment(null, null, null, null, null);
        Assert.True(order.RecordShipment(none, Now.AddHours(1)).IsSuccess);

        Assert.Equal(TrackedOrderStatus.Open, order.Status);
        Assert.Null(order.Carrier);
        Assert.Null(order.TrackingNumber);
        Assert.Null(order.ShippedAt);
        Assert.Equal(
            (TrackedOrderEventKind.ShipmentUpdated, "Open"),
            (order.Events.Last().Kind, order.Events.Last().Detail)
        );

        var steps = order.Events.Count;
        Assert.True(order.RecordShipment(none, Now.AddHours(2)).IsSuccess);
        Assert.Equal(steps, order.Events.Count);
    }

    /// <summary>
    /// A tracking number of spaces is stored as none, so it ships nothing: typed in "Kargo bilgisi" beside a carrier, or
    /// reported by ikas for a marked order with no number of its own.
    /// </summary>
    [Fact]
    public void ABlankTrackingNumber_ShipsNothing()
    {
        var typed = Typed();
        Assert.True(typed.RecordShipment(new OrderShipment("Aras", "   ", null, null, null), Now).IsSuccess);
        Assert.Equal((null, TrackedOrderStatus.Open), (typed.TrackingNumber, typed.Status));

        var marked = Marked();
        marked.ApplyChannel(Channel(shipment: new OrderShipment("DHL", "  ", null, null, null), changedAt: Now), Now);
        Assert.Equal((null, TrackedOrderStatus.Open), (marked.TrackingNumber, marked.Status));
    }

    /// <summary>
    /// The tenant's terms — urgency, ship-after day, its notes — saved in the form mark nothing, as in the drawer: the sync
    /// never touches them. The edit is still a step, and the save reads the switch as on any save that changes nothing the
    /// web shop owns: the form opens on the order's own mark, so the mark held stays, and one turned off is cleared.
    /// </summary>
    [Fact]
    public void AWebOrdersTermsSavedInTheForm_MarkNothing_AndReadTheSwitch()
    {
        Result SaveUrgent(TrackedOrder order, bool markUpdated) =>
            order.Edit(
                new OrderCustomer("Naz Çalışkan", "05377778899", "İstanbul", "Başakşehir", "Gül sk. 3"),
                new OrderTerms(null, true, null, null),
                OrderPaymentMethod.CardOnDelivery,
                0m,
                null,
                [Draft("l-1")],
                [1],
                Now.AddHours(1),
                paymentStatus: null,
                orderedAt: null,
                total: null,
                markUpdated: markUpdated
            );

        var unmarked = Imported();
        Assert.True(SaveUrgent(unmarked, markUpdated: false).IsSuccess);
        Assert.Null(unmarked.MarkedUpdatedAt);
        Assert.Equal(
            (TrackedOrderEventKind.Edited, "Urgent"),
            (unmarked.Events.Last().Kind, unmarked.Events.Last().Detail)
        );

        var kept = Marked();
        Assert.True(SaveUrgent(kept, markUpdated: true).IsSuccess);
        Assert.Equal(Now, kept.MarkedUpdatedAt);

        var handedBack = Marked();
        Assert.True(SaveUrgent(handedBack, markUpdated: false).IsSuccess);
        Assert.Null(handedBack.MarkedUpdatedAt);
    }

    /// <summary>
    /// A marked web order's status follows ikas forward — a return reaches it as a status, never as a day — and never back;
    /// ikas's cancel is the customer's and cancels it.
    /// </summary>
    [Fact]
    public void AMarkedWebOrder_FollowsIkasForwardToReturned_AndIkasCancelCancelsIt()
    {
        var returned = Marked();
        returned.ApplyChannel(
            Channel(
                TrackedOrderStatus.Returned,
                shipment: new OrderShipment("DHL", "1", null, Now, null),
                changedAt: Now
            ),
            Now
        );
        Assert.Equal(TrackedOrderStatus.Returned, returned.Status);

        var delivered = Marked();
        delivered.RecordShipment(new OrderShipment("DHL", "1", null, Now, Now.AddDays(1)), Now);
        delivered.ApplyChannel(Channel(TrackedOrderStatus.Shipped, "1", changedAt: Now), Now);
        Assert.Equal(TrackedOrderStatus.Delivered, delivered.Status);

        var cancelled = Marked();
        var later = Now.AddHours(1);
        Assert.True(cancelled.ApplyChannel(Channel(TrackedOrderStatus.Cancelled, changedAt: later), later));
        Assert.Equal(TrackedOrderStatus.Cancelled, cancelled.Status);
        Assert.Equal(later, cancelled.CancelledAt);
        Assert.Equal(
            (TrackedOrderEventKind.ShipmentUpdated, "Cancelled"),
            (cancelled.Events.Last().Kind, cancelled.Events.Last().Detail)
        );
    }

    /// <summary>A web order cancelled in the panel needs no mark: ikas never reopens it, and its own status is kept apart.</summary>
    [Fact]
    public void AWebOrderCancelledInThePanel_StaysCancelled_UnmarkedOrNot()
    {
        var order = Imported();
        Assert.True(order.Cancel(Now, Reason).IsSuccess);
        Assert.Null(order.MarkedUpdatedAt);

        var later = Now.AddDays(1);
        order.ApplyChannel(Channel(TrackedOrderStatus.Open, changedAt: later, address: "Yeni adres"), later);

        Assert.Equal(TrackedOrderStatus.Cancelled, order.Status);
        Assert.Equal(Now, order.CancelledAt);
        Assert.Equal(TrackedOrderStatus.Open, order.ChannelStatus);
        Assert.Equal("Yeni adres", order.AddressLine); // unmarked: everything else still follows ikas

        var marked = Marked();
        Assert.True(marked.Cancel(Now, Reason).IsSuccess);
        marked.ApplyChannel(Channel(TrackedOrderStatus.Shipped, "1", changedAt: later), later);
        Assert.Equal(TrackedOrderStatus.Cancelled, marked.Status);
        Assert.Equal(Now, marked.CancelledAt);
    }

    /// <summary>
    /// ikas catching up with a cancel made in the panel is only ikas's own status: the panel's moment stays, and the
    /// history says nothing new.
    /// </summary>
    [Fact]
    public void IkasCancellingAnOrderCancelledInThePanel_ChangesOnlyItsOwnStatus()
    {
        var order = Imported();
        order.Cancel(Now, Reason);
        var steps = order.Events.Count;

        var later = Now.AddDays(1);
        var changed = order.ApplyChannel(
            Channel(TrackedOrderStatus.Cancelled, changedAt: later) with
            {
                CancelledAt = later,
            },
            later
        );

        Assert.False(changed);
        Assert.Equal(TrackedOrderStatus.Cancelled, order.ChannelStatus);
        Assert.Equal(Now, order.CancelledAt);
        Assert.Equal(steps, order.Events.Count);
    }

    /// <summary>
    /// Cancelled in the panel while ikas does not say cancelled is a conflict: the cancel there is still to be made — and
    /// when the parcel has left, on its way or delivered, there is a parcel to stop. Two answers leave nothing to do:
    /// ikas cancelled it too, and ikas has it returned (the parcel is back, and the flag could never go).
    /// </summary>
    [Theory]
    [InlineData(TrackedOrderStatus.Open, true)]
    [InlineData(TrackedOrderStatus.Shipped, true)]
    [InlineData(TrackedOrderStatus.Delivered, true)]
    [InlineData(TrackedOrderStatus.Returned, false)]
    [InlineData(TrackedOrderStatus.Cancelled, false)]
    public void ACancelledWebOrder_IsInConflict_WhileIkasHasNotCancelledItNorTakenItBack(
        TrackedOrderStatus ikas,
        bool conflict
    )
    {
        var order = Imported();
        order.Cancel(Now, Reason);
        var later = Now.AddDays(1);
        order.ApplyChannel(Channel(ikas, "1", changedAt: later), later);

        Assert.Equal(ikas, order.ChannelStatus);
        Assert.Equal(conflict, order.HasChannelConflict);
    }

    /// <summary>
    /// ikas catching up with the panel's cancel — the tenant cancelled it there too — is what ends a conflict that was only
    /// a cancel still to be made: the sync turn writes ikas's status, and the flag goes with no step of its own.
    /// </summary>
    [Fact]
    public void ACancelNotYetMadeInIkas_IsAConflict_UntilIkasCancelsItToo()
    {
        var order = Imported();
        order.Cancel(Now, Reason);
        Assert.True(order.HasChannelConflict);

        var later = Now.AddDays(1);
        order.ApplyChannel(Channel(TrackedOrderStatus.Cancelled, changedAt: later) with { CancelledAt = later }, later);

        Assert.False(order.HasChannelConflict);
    }

    /// <summary>A marked web order whose parcel the tenant typed as returned — the panel says Returned.</summary>
    private static TrackedOrder ReturnedHere()
    {
        var order = Marked();
        order.RecordShipment(new OrderShipment("DHL", "1", null, Now, null, Now.AddDays(1)), Now.AddDays(1));
        return order;
    }

    /// <summary>
    /// Returned in the panel is as closed as cancelled: the panel never writes to ikas, so an order ikas still has open
    /// — or shipped, or delivered — is a return still to be made there (a refund, which ikas reads as Returned). Two
    /// answers leave nothing to do: ikas has it returned, and ikas cancelled it (the way it closes an order it never
    /// shipped and was not paid).
    /// </summary>
    [Theory]
    [InlineData(TrackedOrderStatus.Open, true)]
    [InlineData(TrackedOrderStatus.Shipped, true)]
    [InlineData(TrackedOrderStatus.Delivered, true)]
    [InlineData(TrackedOrderStatus.Returned, false)]
    [InlineData(TrackedOrderStatus.Cancelled, false)]
    public void AReturnedWebOrder_IsInConflict_WhileIkasHasNotClosedItEither(TrackedOrderStatus ikas, bool conflict)
    {
        var order = ReturnedHere();
        Assert.Equal(TrackedOrderStatus.Returned, order.Status);

        var later = Now.AddDays(2);
        order.ApplyChannel(Channel(ikas, "1", changedAt: later), later);

        Assert.Equal(ikas, order.ChannelStatus);
        Assert.Equal(conflict, order.HasChannelConflict);
    }

    /// <summary>
    /// The way to close an unpaid order that was never shipped is a cancel in ikas. On an order the panel holds returned
    /// that cancel is only ikas catching up: the return stands, with its day and its place in the customer's returns,
    /// and the history says nothing new.
    /// </summary>
    [Fact]
    public void IkasCancellingAnOrderReturnedInThePanel_LeavesItReturned()
    {
        var order = ReturnedHere();
        var steps = order.Events.Count;

        var later = Now.AddDays(2);
        var changed = order.ApplyChannel(
            Channel(TrackedOrderStatus.Cancelled, changedAt: later) with
            {
                CancelledAt = later,
            },
            later
        );

        Assert.False(changed);
        Assert.Equal(TrackedOrderStatus.Returned, order.Status);
        Assert.Equal(TrackedOrderStatus.Cancelled, order.ChannelStatus);
        Assert.Null(order.CancelledAt);
        Assert.Null(order.CancelReasonId);
        Assert.Null(order.CancelSystemReason);
        Assert.Equal(steps, order.Events.Count);
    }

    /// <summary>Nothing disagrees about an order that is not closed here, and a typed order has no web shop to disagree.</summary>
    [Fact]
    public void AnOrderNotClosedHere_OrATypedOne_IsInNoConflict()
    {
        var sent = Imported();
        var later = Now.AddDays(1);
        sent.ApplyChannel(Channel(TrackedOrderStatus.Shipped, "1", changedAt: later), later);
        Assert.False(sent.HasChannelConflict);

        var typed = Typed();
        typed.Cancel(Now, Reason);
        Assert.False(typed.HasChannelConflict);

        var typedReturned = Typed();
        typedReturned.RecordShipment(new OrderShipment("DHL", "1", null, Now, null, Now.AddDays(1)), Now.AddDays(1));
        Assert.Equal(TrackedOrderStatus.Returned, typedReturned.Status);
        Assert.False(typedReturned.HasChannelConflict);
    }

    [Fact]
    public void ReopeningATypedOrder_PutsItWhereItsParcelSays_AndItCanBeCancelledAgain()
    {
        var order = Typed();
        order.RecordShipment(new OrderShipment("DHL", "1", null, Now, null), Now);
        Assert.Equal(TrackedOrderStatus.Shipped, order.Status);
        order.Cancel(Now.AddHours(1), Reason);

        var reopened = order.Reopen(Now.AddHours(2));

        Assert.True(reopened.IsSuccess);
        Assert.Equal(TrackedOrderStatus.Shipped, order.Status);
        Assert.Null(order.CancelledAt);
        Assert.Equal(TrackedOrderEventKind.Reopened, order.Events.Last().Kind);
        Assert.Equal(Now.AddHours(2), order.LastActivityAt);
        Assert.True(order.Cancel(Now.AddHours(3), Reason).IsSuccess);
    }

    [Fact]
    public void ReopeningATypedOrderWithNoParcel_OpensIt()
    {
        var order = Typed();
        order.Cancel(Now, Reason);

        Assert.True(order.Reopen(Now.AddHours(1)).IsSuccess);

        Assert.Equal(TrackedOrderStatus.Open, order.Status);
    }

    /// <summary>
    /// A web order is ikas's whole while unmarked: reopened, it stands where ikas says — what the sync's next turn would
    /// set — and the conflict is over.
    /// </summary>
    [Fact]
    public void ReopeningAnUnmarkedWebOrder_TakesIkasStatus_AndEndsTheConflict()
    {
        var order = Imported();
        order.Cancel(Now, Reason);
        var later = Now.AddDays(1);
        order.ApplyChannel(Channel(TrackedOrderStatus.Delivered, "1", changedAt: later), later);
        Assert.True(order.HasChannelConflict);

        Assert.True(order.Reopen(later).IsSuccess);

        Assert.Equal(TrackedOrderStatus.Delivered, order.Status);
        Assert.Null(order.CancelledAt);
        Assert.False(order.HasChannelConflict);
    }

    /// <summary>A marked order is the panel's: its parcel counts beside ikas's, the further of the two — never below either.</summary>
    [Fact]
    public void ReopeningAMarkedWebOrder_TakesTheFurtherOfItsParcelAndIkas()
    {
        var ikasFurther = Marked();
        ikasFurther.Cancel(Now, Reason);
        var later = Now.AddDays(1);
        ikasFurther.ApplyChannel(Channel(TrackedOrderStatus.Delivered, changedAt: later), later);
        Assert.True(ikasFurther.Reopen(later).IsSuccess);
        Assert.Equal(TrackedOrderStatus.Delivered, ikasFurther.Status);

        var parcelFurther = Marked();
        parcelFurther.RecordShipment(new OrderShipment("MNG", "7", null, Now, Now.AddDays(1)), Now);
        parcelFurther.Cancel(Now.AddDays(2), Reason);
        parcelFurther.ApplyChannel(Channel(TrackedOrderStatus.Open, changedAt: later), later);
        Assert.True(parcelFurther.Reopen(later).IsSuccess);
        Assert.Equal(TrackedOrderStatus.Delivered, parcelFurther.Status);
    }

    [Fact]
    public void ReopeningAnOrderThatIsNotCancelled_IsRefused_AndRecordsNothing()
    {
        var order = Typed();
        var steps = order.Events.Count;

        Assert.Equal(OrderTrackingErrors.NotCancelledToReopen, order.Reopen(Now).Error);
        Assert.Equal(steps, order.Events.Count);
    }

    /// <summary>Reopened here, ikas's cancel would close it again on the sync's next turn — so it is not reopened.</summary>
    [Fact]
    public void ReopeningAnOrderIkasCancelledToo_IsRefused()
    {
        var order = Imported();
        order.Cancel(Now, Reason);
        var later = Now.AddDays(1);
        order.ApplyChannel(Channel(TrackedOrderStatus.Cancelled, changedAt: later) with { CancelledAt = later }, later);
        var steps = order.Events.Count;

        Assert.Equal(OrderTrackingErrors.ChannelCancelled, order.CanReopen().Error);
        Assert.Equal(OrderTrackingErrors.ChannelCancelled, order.Reopen(later).Error);
        Assert.Equal(TrackedOrderStatus.Cancelled, order.Status);
        Assert.Equal(steps, order.Events.Count);
    }

    /// <summary>Reopening hands the order back to the sync, not to the panel: ikas can still cancel it later.</summary>
    [Fact]
    public void AReopenedWebOrder_FollowsIkasAgain_ItsCancelIncluded()
    {
        var order = Imported();
        order.Cancel(Now, Reason);
        Assert.True(order.Reopen(Now.AddHours(1)).IsSuccess);

        var later = Now.AddDays(1);
        order.ApplyChannel(Channel(TrackedOrderStatus.Cancelled, changedAt: later) with { CancelledAt = later }, later);

        Assert.Equal(TrackedOrderStatus.Cancelled, order.Status);
    }

    /// <summary>An unmarked web order — never marked, or handed back — follows ikas entirely, as before.</summary>
    [Fact]
    public void AnUnmarkedWebOrder_FollowsIkasEntirely()
    {
        var order = Imported();
        EditWeb(order, address: "Panel adres", total: 1500m);
        order.SetMarkedUpdated(false, Now);

        order.ApplyChannel(Channel(changedAt: Now, address: "ikas adres"), Now);

        Assert.Equal("ikas adres", order.AddressLine);
        Assert.Equal(1859m, order.Total);
    }

    /// <summary>ikas's own status is kept apart on every sync turn, marked or not — and from the first sight.</summary>
    [Fact]
    public void EverySyncTurn_WritesIkasOwnStatus()
    {
        var unmarked = Imported();
        Assert.Equal(TrackedOrderStatus.Open, unmarked.ChannelStatus);
        unmarked.ApplyChannel(Channel(TrackedOrderStatus.Shipped, "1", changedAt: Now), Now);
        Assert.Equal(TrackedOrderStatus.Shipped, unmarked.ChannelStatus);

        var marked = Marked();
        marked.ApplyChannel(Channel(TrackedOrderStatus.Shipped, "1", changedAt: Now), Now);
        Assert.Equal(TrackedOrderStatus.Shipped, marked.ChannelStatus);
    }

    /// <summary>A marked web order read again as it was changes nothing and records nothing.</summary>
    [Fact]
    public void AMarkedWebOrderReadAgainUnchanged_IsNotRewritten()
    {
        var order = Marked();
        var steps = order.Events.Count;

        Assert.False(order.ApplyChannel(Channel(), Now));
        Assert.Equal(steps, order.Events.Count);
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

        var edited = order.Edit(
            new OrderCustomer("Ayşe", "05321112233", "İstanbul", "Avcılar", "Yeni adres"),
            new OrderTerms(null, false, null, null),
            null,
            0m,
            null,
            [Draft("a", "A B nazar")],
            [1],
            Now,
            paymentStatus: null,
            orderedAt: null,
            total: null,
            markUpdated: false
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
    /// "Güncellendi" is the order's, a switch the tenant turns on and off: set once — the first moment stays — and cleared
    /// when the switch goes off, each change a step of its own.
    /// </summary>
    [Fact]
    public void TheMark_IsTheOrders_SetAndClearedByTheSwitch()
    {
        var order = Typed();

        Assert.True(order.SetMarkedUpdated(true, Now).IsSuccess);
        Assert.Equal(Now, order.MarkedUpdatedAt);
        Assert.True(order.IsMarkedUpdated);

        Assert.True(order.SetMarkedUpdated(true, Now.AddHours(1)).IsSuccess);
        Assert.Equal(Now, order.MarkedUpdatedAt); // set once: the first moment stays

        Assert.True(order.SetMarkedUpdated(false, Now.AddHours(2)).IsSuccess);
        Assert.Null(order.MarkedUpdatedAt);
        Assert.False(order.IsMarkedUpdated);

        Assert.Equal(
            [TrackedOrderEventKind.OrderMarkedUpdated, TrackedOrderEventKind.OrderUnmarkedUpdated],
            order
                .Events.Select(e => e.Kind)
                .Where(k => k is TrackedOrderEventKind.OrderMarkedUpdated or TrackedOrderEventKind.OrderUnmarkedUpdated)
        );
    }

    /// <summary>A switch that changes nothing — on already on, off already off — writes no step.</summary>
    [Fact]
    public void TheMarkSwitch_ThatChangesNothing_LeavesNoStep()
    {
        var order = Typed();
        var steps = order.Events.Count;

        Assert.True(order.SetMarkedUpdated(false, Now).IsSuccess);
        Assert.Equal(steps, order.Events.Count);

        order.SetMarkedUpdated(true, Now);
        Assert.True(order.SetMarkedUpdated(true, Now.AddHours(1)).IsSuccess);
        Assert.Equal(steps + 1, order.Events.Count);
    }

    /// <summary>The mark is on a web order too — "Güncellendi" is how the tenant takes one over.</summary>
    [Fact]
    public void AWebOrder_CanBeMarked()
    {
        var order = Imported();

        Assert.True(order.SetMarkedUpdated(true, Now).IsSuccess);
        Assert.Equal(Now, order.MarkedUpdatedAt);
    }

    [Fact]
    public void ACancelledOrder_IsNotMarked()
    {
        var order = Typed();
        Assert.True(order.Cancel(Now, Reason).IsSuccess);

        Assert.Equal(OrderTrackingErrors.Cancelled.Code, order.SetMarkedUpdated(true, Now).Error.Code);
        Assert.Null(order.MarkedUpdatedAt);
    }

    /// <summary>A marked order cancelled keeps its mark, and the switch cannot clear it any more: it is past marking.</summary>
    [Fact]
    public void ACancelledOrder_KeepsItsMark_AndTheSwitchCannotClearIt()
    {
        var order = Typed();
        order.SetMarkedUpdated(true, Now);
        Assert.True(order.Cancel(Now.AddHours(1), Reason).IsSuccess);
        Assert.Equal(Now, order.MarkedUpdatedAt);

        Assert.Equal(OrderTrackingErrors.Cancelled.Code, order.SetMarkedUpdated(false, Now.AddHours(2)).Error.Code);
        Assert.Equal(Now, order.MarkedUpdatedAt);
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

    /// <summary>A cancelled order's pieces are not made any more: one piece is refused as the list's ticked ones are.</summary>
    [Fact]
    public void ACancelledOrder_TakesNoStage()
    {
        var order = Imported();
        order.ApplyChannel(Channel(TrackedOrderStatus.Cancelled, null, [Draft("l-1")]), Now);
        var line = Assert.Single(order.Lines);

        var set = order.SetLineStage(line.Id, 4, "P18", Now);

        Assert.Equal(OrderTrackingErrors.Cancelled, set.Error);
        Assert.Null(line.ProductionStageId);
    }

    /// <summary>
    /// A parcel that has left may still hold the stage its pieces were last given: the tenant sets it right, with the day
    /// and the step a move on an open order takes.
    /// </summary>
    [Theory]
    [InlineData(TrackedOrderStatus.Shipped)]
    [InlineData(TrackedOrderStatus.Delivered)]
    [InlineData(TrackedOrderStatus.Returned)]
    public void AnOrderWhoseParcelHasLeft_StillTakesAStage(TrackedOrderStatus status)
    {
        var order = Imported();
        order.ApplyChannel(Channel(status, null, [Draft("l-1")]), Now);
        var line = Assert.Single(order.Lines);

        var set = order.SetLineStage(line.Id, 4, "P18", Now.AddDays(3));

        Assert.True(set.IsSuccess);
        Assert.Equal(status, order.Status);
        Assert.Equal(4, line.ProductionStageId);
        Assert.Equal(Now.AddDays(3), line.StageSetAt);
        Assert.Equal(TrackedOrderEventKind.StageChanged, order.Events.Last().Kind);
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
