using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Tests.OrderTracking;

/// <summary>
/// A row of DHL's shipment export, kept as the tenant's parcel: DHL's sentence read as a step, and an older export
/// uploaded after a newer one never moving the parcel back.
/// </summary>
public class DhlParcelTests
{
    private static readonly DateTimeOffset Seen = new(2026, 11, 3, 9, 0, 0, TimeSpan.Zero);

    private static readonly DateOnly Shipped = new(2026, 10, 28);

    private static DhlParcelData Row(
        string sentence,
        string shortWord,
        DateOnly? deliveredOn = null,
        DateOnly? returnStartedOn = null,
        DateOnly? returnedOn = null
    ) =>
        new(
            "123456789012",
            Shipped,
            "RF-1",
            "AYŞE YILMAZ",
            "AFYON",
            1500m,
            sentence,
            shortWord,
            deliveredOn,
            returnStartedOn,
            returnedOn,
            "SUBE.NET"
        );

    /// <summary>
    /// DHL's sentence, folded, names the step; a sentence the table does not know falls back to the short word. "Geri
    /// Geliyor" is home only once the return reached the sender (<c>IADE TESLIM TARIHI</c>).
    /// </summary>
    [Theory]
    [InlineData("Teslim Edildi", "Teslim", false, CarrierStep.Delivered)]
    [InlineData("TESLİM EDİLDİ", "", false, CarrierStep.Delivered)]
    [InlineData("Geri Geliyor", "İade", true, CarrierStep.Returned)]
    [InlineData("Geri Geliyor", "İade", false, CarrierStep.ComingBack)]
    [InlineData("Teslim Edilemedi", "Devir", false, CarrierStep.Undelivered)]
    [InlineData("Alıcı Adresine Yönlendirildi", "Kuryede", false, CarrierStep.OutForDelivery)]
    [InlineData("Varış Birimine Ulaştı", "Şubede", false, CarrierStep.AtBranch)]
    [InlineData("Transfer Aşamasında", "Yolda", false, CarrierStep.InTransit)]
    [InlineData("Başka bir cümle", "Teslim", false, CarrierStep.Delivered)]
    [InlineData("Başka bir cümle", "IADE", true, CarrierStep.Returned)]
    [InlineData("Başka bir cümle", "Devir", false, CarrierStep.Undelivered)]
    [InlineData("Başka bir cümle", "kuryede", false, CarrierStep.OutForDelivery)]
    [InlineData("Başka bir cümle", "Subede", false, CarrierStep.AtBranch)]
    public void StepOf_ReadsDhlsSentences(string sentence, string shortWord, bool returned, CarrierStep step) =>
        Assert.Equal(
            step,
            DhlParcel.StepOf(
                Row(
                    sentence,
                    shortWord,
                    returnStartedOn: returned ? Shipped.AddDays(3) : null,
                    returnedOn: returned ? Shipped.AddDays(5) : null
                )
            )
        );

    /// <summary>A sentence DHL starts writing tomorrow is still a parcel on its way, and it is shown as DHL wrote it.</summary>
    [Fact]
    public void AnUnknownSentence_IsInTransit_AndKeptAsWritten()
    {
        var parcel = DhlParcel.From(Row("Gümrükte Bekliyor", "Gümrük"), Seen).Value;

        Assert.Equal(CarrierStep.InTransit, parcel.Step);
        Assert.Equal("Gümrükte Bekliyor", parcel.StatusText);
        Assert.Equal("Gümrük", parcel.ShortStatus);
    }

    /// <summary>
    /// An export from before the delivery, uploaded after the one that delivered it, leaves the parcel delivered and its
    /// day as it was; a later return is taken — Delivered → Returned is forward.
    /// </summary>
    [Fact]
    public void AnOlderRow_NeverMovesADeliveredParcelBack()
    {
        var delivered = Shipped.AddDays(2);
        var parcel = DhlParcel.From(Row("Teslim Edildi", "Teslim", deliveredOn: delivered), Seen).Value;

        Assert.False(parcel.Update(Row("Teslim Edilemedi", "Devir"), Seen.AddHours(1)).Value);
        Assert.Equal(CarrierStep.Delivered, parcel.Step);
        Assert.Equal(delivered, parcel.DeliveredOn);
        Assert.Equal("Teslim Edildi", parcel.StatusText);
        Assert.Equal(Seen.AddHours(1), parcel.SeenAt);

        var returned = Shipped.AddDays(9);
        Assert.True(
            parcel
                .Update(
                    Row("Geri Geliyor", "İade", deliveredOn: delivered, Shipped.AddDays(6), returned),
                    Seen.AddHours(2)
                )
                .Value
        );
        Assert.Equal(CarrierStep.Returned, parcel.Step);
        Assert.Equal(returned, parcel.ReturnedOn);
    }

    /// <summary>A returned parcel is never undone by the row that delivered it, nor by one still travelling back.</summary>
    [Fact]
    public void AnOlderRow_NeverMovesAReturnedParcelBack()
    {
        var parcel = DhlParcel
            .From(
                Row("Geri Geliyor", "İade", returnStartedOn: Shipped.AddDays(3), returnedOn: Shipped.AddDays(6)),
                Seen
            )
            .Value;

        Assert.False(parcel.Update(Row("Geri Geliyor", "İade", returnStartedOn: Shipped.AddDays(3)), Seen).Value);
        Assert.False(parcel.Update(Row("Teslim Edildi", "Teslim", deliveredOn: Shipped.AddDays(2)), Seen).Value);
        Assert.Equal(CarrierStep.Returned, parcel.Step);
        Assert.Null(parcel.DeliveredOn);
    }

    /// <summary>Between the steps on the road there is no order to keep: the latest upload says where the parcel is.</summary>
    [Fact]
    public void OnTheRoad_TheLatestRowIsTaken()
    {
        var parcel = DhlParcel.From(Row("Teslim Edilemedi", "Devir"), Seen).Value;

        Assert.True(parcel.Update(Row("Alıcı Adresine Yönlendirildi", "Kuryede"), Seen.AddHours(1)).Value);
        Assert.Equal(CarrierStep.OutForDelivery, parcel.Step);
    }

    /// <summary>The same row in the next export changes nothing but when it was last seen.</summary>
    [Fact]
    public void TheSameRowAgain_ChangesOnlySeenAt()
    {
        var parcel = DhlParcel.From(Row("Transfer Aşamasında", "Yolda"), Seen).Value;

        Assert.False(parcel.Update(Row("Transfer Aşamasında", "Yolda"), Seen.AddHours(3)).Value);
        Assert.Equal(Seen.AddHours(3), parcel.SeenAt);
    }

    /// <summary>A parcel waits with its reason, and tying it clears the wait.</summary>
    [Fact]
    public void Tied_ClearsTheWait()
    {
        var parcel = DhlParcel.From(Row("Transfer Aşamasında", "Yolda"), Seen).Value;

        parcel.Wait(DhlWaitReason.OrderHasParcel, 42);
        Assert.Equal((DhlWaitReason.OrderHasParcel, 42), (parcel.WaitReason!.Value, parcel.WaitOrderId!.Value));

        parcel.Tied();
        Assert.Null(parcel.WaitReason);
        Assert.Null(parcel.WaitOrderId);
    }

    /// <summary>
    /// A wait names the order it would have tied to exactly when its reason is about one: a reason without its order, or
    /// "no order" beside one, is the caller's mistake.
    /// </summary>
    [Fact]
    public void AWait_NamesAnOrderExactlyWhenItsReasonDoes()
    {
        var parcel = DhlParcel.From(Row("Transfer Aşamasında", "Yolda"), Seen).Value;

        Assert.Throws<ArgumentException>(() => parcel.Wait(DhlWaitReason.OrderHasOtherNumber, null));
        Assert.Throws<ArgumentException>(() => parcel.Wait(DhlWaitReason.NoOrder, 42));
        Assert.Null(parcel.WaitReason);

        parcel.Wait(DhlWaitReason.NoOrder, null);
        Assert.Equal(DhlWaitReason.NoOrder, parcel.WaitReason);
    }

    /// <summary>
    /// "Eşleşmeyi kaldır" leaves the parcel waiting for a person, beside no order; only a person's hand says so — a rule's
    /// wait never does — and a person's tie clears it.
    /// </summary>
    [Fact]
    public void Untied_WaitsForAPerson_AndATieClearsIt()
    {
        var parcel = DhlParcel.From(Row("Transfer Aşamasında", "Yolda"), Seen).Value;
        parcel.Wait(DhlWaitReason.OrderHasParcel, 42);

        parcel.Untied();
        Assert.Equal(((DhlWaitReason?)DhlWaitReason.UntiedByHand, (int?)null), (parcel.WaitReason, parcel.WaitOrderId));

        Assert.Throws<ArgumentException>(() => parcel.Wait(DhlWaitReason.UntiedByHand, null));
        Assert.Throws<ArgumentException>(() => parcel.Wait(DhlWaitReason.UntiedByHand, 42));
        Assert.Equal(DhlWaitReason.UntiedByHand, parcel.WaitReason);

        parcel.Tied();
        Assert.Null(parcel.WaitReason);
    }

    /// <summary>
    /// "Yok say": a person sets a waiting parcel aside. It waits for no one, beside no order — whatever it waited for — and only
    /// a person's hand says so: a rule's wait never does.
    /// </summary>
    [Fact]
    public void Dismissed_SetsAWaitingParcelAside_BesideNoOrder()
    {
        var parcel = DhlParcel.From(Row("Transfer Aşamasında", "Yolda"), Seen).Value;
        parcel.Wait(DhlWaitReason.OrderHasParcel, 42);

        Assert.True(parcel.Dismiss().IsSuccess);

        Assert.Equal(((DhlWaitReason?)DhlWaitReason.Dismissed, (int?)null), (parcel.WaitReason, parcel.WaitOrderId));
        Assert.Throws<ArgumentException>(() => parcel.Wait(DhlWaitReason.Dismissed, null));
        Assert.Equal(DhlWaitReason.Dismissed, parcel.WaitReason);
    }

    /// <summary>A tied parcel holds orders: it is untied first ("Eşleşmeyi kaldır"), never set aside under them.</summary>
    [Fact]
    public void ATiedParcel_CannotBeDismissed()
    {
        var parcel = DhlParcel.From(Row("Transfer Aşamasında", "Yolda"), Seen).Value;
        parcel.Tied();

        Assert.Equal(OrderTrackingErrors.DhlParcelNotWaiting, parcel.Dismiss().Error);
        Assert.Null(parcel.WaitReason);
    }

    /// <summary>Taking it back leaves it waiting for an order — the next upload tries its rules on it again.</summary>
    [Fact]
    public void Restored_LeavesTheParcelWaitingForAnOrder_AndOnlyADismissedOneCanBe()
    {
        var parcel = DhlParcel.From(Row("Transfer Aşamasında", "Yolda"), Seen).Value;
        parcel.Wait(DhlWaitReason.NoOrder, null);
        Assert.Equal(OrderTrackingErrors.DhlParcelNotDismissed, parcel.Restore().Error);
        Assert.True(parcel.Dismiss().IsSuccess);

        Assert.True(parcel.Restore().IsSuccess);

        Assert.Equal(((DhlWaitReason?)DhlWaitReason.NoOrder, (int?)null), (parcel.WaitReason, parcel.WaitOrderId));
        Assert.Equal(OrderTrackingErrors.DhlParcelNotDismissed, parcel.Restore().Error);
    }

    /// <summary>
    /// A parcel set aside is still DHL's: a later row brings its news (delivered, back), and it stays set aside — a
    /// person's tie, or taking it back, is what moves it.
    /// </summary>
    [Fact]
    public void ADismissedParcel_StillTakesItsRows_AndStaysDismissed()
    {
        var parcel = DhlParcel.From(Row("Transfer Aşamasında", "Yolda"), Seen).Value;
        parcel.Wait(DhlWaitReason.NoOrder, null);
        parcel.Dismiss();

        var changed = parcel.Update(Row("Teslim Edildi", "Teslim", deliveredOn: Shipped.AddDays(2)), Seen.AddHours(1));

        Assert.True(changed.Value);
        Assert.Equal((CarrierStep.Delivered, (DhlWaitReason?)DhlWaitReason.Dismissed), (parcel.Step, parcel.WaitReason));

        parcel.Tied();
        Assert.Null(parcel.WaitReason);
    }

    /// <summary>A row without a tracking number is no parcel: it is neither kept nor read onto one already kept.</summary>
    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void ARowWithoutANumber_IsRefused(string number)
    {
        var blank = Row("Teslim Edildi", "Teslim", deliveredOn: Shipped.AddDays(2)) with { TrackingNumber = number };
        var parcel = DhlParcel.From(Row("Transfer Aşamasında", "Yolda"), Seen).Value;

        Assert.Equal(OrderTrackingErrors.DhlParcelIncomplete, DhlParcel.From(blank, Seen).Error);
        Assert.Equal(OrderTrackingErrors.DhlParcelIncomplete, parcel.Update(blank, Seen.AddHours(1)).Error);
        Assert.Equal(
            ("123456789012", CarrierStep.InTransit, Seen),
            (parcel.TrackingNumber, parcel.Step, parcel.SeenAt)
        );
    }

    /// <summary>
    /// The Kargolar page's search box finds a parcel by its recipient and its province typed with or without their marks:
    /// both are kept folded, apart, beside the parcel — and kept as a later row changes them.
    /// </summary>
    [Fact]
    public void TheSearchKey_IsTheRecipientAndProvince_Folded()
    {
        var parcel = DhlParcel.From(Row("Transfer Aşamasında", "Yolda"), Seen).Value;
        Assert.Equal("ayse yilmaz|afyon", parcel.SearchKey);

        Assert.True(
            parcel
                .Update(
                    Row("Teslim Edildi", "Teslim", deliveredOn: Shipped.AddDays(2)) with
                    {
                        RecipientName = "IŞIK ÇAĞLAR",
                        City = "İZMİR",
                    },
                    Seen.AddHours(1)
                )
                .Value
        );
        Assert.Equal("isik caglar|izmir", parcel.SearchKey);
        Assert.Equal("isik caglar|izmir", DhlParcel.SearchKeyOf("IŞIK ÇAĞLAR", "İZMİR"));
    }
}
