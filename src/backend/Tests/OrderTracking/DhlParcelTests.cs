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
        var parcel = DhlParcel.From(Row("Gümrükte Bekliyor", "Gümrük"), Seen);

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
        var parcel = DhlParcel.From(Row("Teslim Edildi", "Teslim", deliveredOn: delivered), Seen);

        Assert.False(parcel.Update(Row("Teslim Edilemedi", "Devir"), Seen.AddHours(1)));
        Assert.Equal(CarrierStep.Delivered, parcel.Step);
        Assert.Equal(delivered, parcel.DeliveredOn);
        Assert.Equal("Teslim Edildi", parcel.StatusText);
        Assert.Equal(Seen.AddHours(1), parcel.SeenAt);

        var returned = Shipped.AddDays(9);
        Assert.True(
            parcel.Update(
                Row("Geri Geliyor", "İade", deliveredOn: delivered, Shipped.AddDays(6), returned),
                Seen.AddHours(2)
            )
        );
        Assert.Equal(CarrierStep.Returned, parcel.Step);
        Assert.Equal(returned, parcel.ReturnedOn);
    }

    /// <summary>A returned parcel is never undone by the row that delivered it, nor by one still travelling back.</summary>
    [Fact]
    public void AnOlderRow_NeverMovesAReturnedParcelBack()
    {
        var parcel = DhlParcel.From(
            Row("Geri Geliyor", "İade", returnStartedOn: Shipped.AddDays(3), returnedOn: Shipped.AddDays(6)),
            Seen
        );

        Assert.False(parcel.Update(Row("Geri Geliyor", "İade", returnStartedOn: Shipped.AddDays(3)), Seen));
        Assert.False(parcel.Update(Row("Teslim Edildi", "Teslim", deliveredOn: Shipped.AddDays(2)), Seen));
        Assert.Equal(CarrierStep.Returned, parcel.Step);
        Assert.Null(parcel.DeliveredOn);
    }

    /// <summary>Between the steps on the road there is no order to keep: the latest upload says where the parcel is.</summary>
    [Fact]
    public void OnTheRoad_TheLatestRowIsTaken()
    {
        var parcel = DhlParcel.From(Row("Teslim Edilemedi", "Devir"), Seen);

        Assert.True(parcel.Update(Row("Alıcı Adresine Yönlendirildi", "Kuryede"), Seen.AddHours(1)));
        Assert.Equal(CarrierStep.OutForDelivery, parcel.Step);
    }

    /// <summary>The same row in the next export changes nothing but when it was last seen.</summary>
    [Fact]
    public void TheSameRowAgain_ChangesOnlySeenAt()
    {
        var parcel = DhlParcel.From(Row("Transfer Aşamasında", "Yolda"), Seen);

        Assert.False(parcel.Update(Row("Transfer Aşamasında", "Yolda"), Seen.AddHours(3)));
        Assert.Equal(Seen.AddHours(3), parcel.SeenAt);
    }

    /// <summary>A parcel waits with its reason, and tying it clears the wait.</summary>
    [Fact]
    public void Tied_ClearsTheWait()
    {
        var parcel = DhlParcel.From(Row("Transfer Aşamasında", "Yolda"), Seen);

        parcel.Wait(DhlWaitReason.OrderHasParcel, 42);
        Assert.Equal((DhlWaitReason.OrderHasParcel, 42), (parcel.WaitReason!.Value, parcel.WaitOrderId!.Value));

        parcel.Tied();
        Assert.Null(parcel.WaitReason);
        Assert.Null(parcel.WaitOrderId);
    }
}
