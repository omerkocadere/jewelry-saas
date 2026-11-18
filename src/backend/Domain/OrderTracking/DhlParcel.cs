using KuyumSmart.Domain.Common;

namespace KuyumSmart.Domain.OrderTracking;

/// <summary>One row of DHL's shipment export, as read — the columns the panel uses, before it is kept as a parcel.</summary>
/// <param name="ShippedOn"><c>GONDERI TARIHI</c>: the day the parcel left.</param>
/// <param name="Reference"><c>REFERANS NO</c>: <c>IK-680901-2822-1</c> for an ikas parcel, <c>RF…</c> when typed at DHL.</param>
/// <param name="RecipientName"><c>ALICI ADI</c>: name and surname in one cell, as DHL wrote them.</param>
/// <param name="City"><c>VARIS IL</c>: the province, in DHL's spelling (<c>AFYON</c>).</param>
/// <param name="DoorAmount"><c>KAPIDA TAHSILAT BEDELI</c>: what DHL collects at the door, 0 when nothing.</param>
/// <param name="StatusText"><c>GONDERI DURUM ACIKLAMA</c>: DHL's sentence, shown as written.</param>
/// <param name="ShortStatus"><c>GONDERI KISA ACIKLAMA</c>: DHL's short word.</param>
/// <param name="DeliveredOn"><c>TESLIM TARIHI</c>.</param>
/// <param name="ReturnStartedOn"><c>IADE DONUS TARIHI</c>: the day it turned back.</param>
/// <param name="ReturnedOn"><c>IADE TESLIM TARIHI</c>: the day the return reached the sender.</param>
/// <param name="Source"><c>GONDERI VERI KAYNAGI</c>: <c>SUBE.NET</c>, <c>SUBE.NET-TRENDYOL_MP</c>.</param>
public sealed record DhlParcelData(
    string TrackingNumber,
    DateOnly ShippedOn,
    string? Reference,
    string RecipientName,
    string City,
    decimal DoorAmount,
    string StatusText,
    string ShortStatus,
    DateOnly? DeliveredOn,
    DateOnly? ReturnStartedOn,
    DateOnly? ReturnedOn,
    string? Source
);

/// <summary>
/// A parcel of the tenant's, as DHL's shipment export last told it — keyed by its tracking number, updated by every later
/// upload that carries it (overlapping exports are the normal case). Tied to its order(s) (<see cref="TrackedOrder.DhlParcelId"/>),
/// or waiting for a person (<see cref="WaitReason"/>).
/// </summary>
/// <remarks>
/// An export uploaded after a newer one is older news: it never moves a parcel back from where it came to rest —
/// delivered, returned — nor from on its way back to on its way out (<see cref="Update"/>).
/// </remarks>
public sealed class DhlParcel : BaseAuditableEntity<int>, ITenantEntity
{
    /// <summary>DHL's tracking numbers are 12 digits; the column leaves room should DHL lengthen them.</summary>
    public const int TrackingNumberMaxLength = 20;

    public const int ReferenceMaxLength = 100;
    public const int RecipientNameMaxLength = 200;
    public const int CityMaxLength = 100;

    /// <summary>DHL's sentence, as long as the order keeps its copy (<see cref="TrackedOrder.CarrierStatusTextMaxLength"/>).</summary>
    public const int StatusTextMaxLength = TrackedOrder.CarrierStatusTextMaxLength;

    public const int ShortStatusMaxLength = 50;
    public const int SourceMaxLength = 50;

    /// <summary>The recipient and the province folded, and the separator between them (<see cref="SearchKeyOf"/>).</summary>
    public const int SearchKeyMaxLength = RecipientNameMaxLength + 1 + CityMaxLength;

    /// <summary>What parts the recipient from the province in <see cref="SearchKey"/>: no folded term holds it.</summary>
    public const char SearchKeySeparator = '|';

    public int TenantId { get; set; }

    /// <summary><c>GONDERI NO</c> — one parcel per number in a tenant.</summary>
    public string TrackingNumber { get; private set; } = string.Empty;

    /// <summary><c>GONDERI TARIHI</c>: the day the parcel left.</summary>
    public DateOnly ShippedOn { get; private set; }

    /// <summary><c>REFERANS NO</c>: <c>IK-680901-2822-1</c> for an ikas parcel, <c>RF…</c> when typed at DHL.</summary>
    public string? Reference { get; private set; }

    /// <summary><c>ALICI ADI</c>: name and surname in one cell, as DHL wrote them.</summary>
    public string RecipientName { get; private set; } = string.Empty;

    /// <summary><c>VARIS IL</c>: the province, in DHL's spelling (<c>AFYON</c>).</summary>
    public string City { get; private set; } = string.Empty;

    /// <summary>
    /// The recipient and the province as the Kargolar page's search box reads them (<see cref="SearchKeyOf"/>): kept with
    /// every row that changes them.
    /// </summary>
    public string SearchKey { get; private set; } = string.Empty;

    /// <summary><c>KAPIDA TAHSILAT BEDELI</c>: what DHL collects at the door, 0 when nothing.</summary>
    public decimal DoorAmount { get; private set; }

    /// <summary><c>GONDERI DURUM ACIKLAMA</c>: DHL's sentence, shown as written.</summary>
    public string StatusText { get; private set; } = string.Empty;

    /// <summary><c>GONDERI KISA ACIKLAMA</c>: DHL's short word.</summary>
    public string ShortStatus { get; private set; } = string.Empty;

    /// <summary><c>TESLIM TARIHI</c>.</summary>
    public DateOnly? DeliveredOn { get; private set; }

    /// <summary><c>IADE DONUS TARIHI</c>: the day it turned back.</summary>
    public DateOnly? ReturnStartedOn { get; private set; }

    /// <summary><c>IADE TESLIM TARIHI</c>: the day the return reached the sender.</summary>
    public DateOnly? ReturnedOn { get; private set; }

    /// <summary><c>GONDERI VERI KAYNAGI</c>: <c>SUBE.NET</c>, <c>SUBE.NET-TRENDYOL_MP</c>.</summary>
    public string? Source { get; private set; }

    /// <summary>Where DHL says the parcel is (<see cref="StepOf"/>).</summary>
    public CarrierStep Step { get; private set; }

    /// <summary>When an upload last carried the parcel — moved by every one, whether it changed anything or not.</summary>
    public DateTimeOffset SeenAt { get; private set; }

    /// <summary>Why the parcel is not tied: waiting for a person, or set aside by one. Null once it is tied, or before it was tried.</summary>
    /// <remarks>
    /// <see cref="DhlWaitReason.UntiedByHand"/> is set by <see cref="Untied"/> alone and <see cref="DhlWaitReason.Dismissed"/>
    /// by <see cref="Dismiss"/> alone, never by <see cref="Wait"/>.
    /// </remarks>
    public DhlWaitReason? WaitReason { get; private set; }

    /// <summary>
    /// The order the parcel would have tied to but for <see cref="WaitReason"/> — the ikas order holding another number,
    /// the order holding another parcel. A note for the person, not a key: the order may be gone by the time it is read.
    /// </summary>
    public int? WaitOrderId { get; private set; }

    private DhlParcel() { }

    /// <summary>A parcel seen for the first time. A row without a tracking number is none, and is refused.</summary>
    public static Result<DhlParcel> From(DhlParcelData data, DateTimeOffset seenAt)
    {
        if (!HasNumber(data))
            return Result.Failure<DhlParcel>(OrderTrackingErrors.DhlParcelIncomplete);

        var parcel = new DhlParcel { SeenAt = seenAt };
        parcel.Apply(data);
        return parcel;
    }

    /// <summary>
    /// The parcel as a later upload carries it. Says whether anything but <see cref="SeenAt"/> changed: the same row again
    /// changes nothing, and a row that would move the parcel back (<see cref="Reach"/>) is older news, left unread. A row
    /// without a tracking number is refused, and the parcel left as it was.
    /// </summary>
    public Result<bool> Update(DhlParcelData data, DateTimeOffset seenAt)
    {
        if (!HasNumber(data))
            return Result.Failure<bool>(OrderTrackingErrors.DhlParcelIncomplete);

        SeenAt = seenAt;
        if (Reach(StepOf(data)) < Reach(Step))
            return false;

        var before = Data();
        Apply(data);
        return Data() != before;
    }

    private static bool HasNumber(DhlParcelData data) =>
        OrderText.Clean(data.TrackingNumber, TrackingNumberMaxLength) is not null;

    /// <summary>
    /// A recipient and a province as <see cref="SearchKey"/> holds them: each folded (<see cref="TextFolding.FoldDiacritics"/>
    /// — "IŞIK ÇAĞLAR" is "isik caglar"), apart by <see cref="SearchKeySeparator"/>, so a term never runs from the name's
    /// end into the province. The migration that wrote the keys of the parcels already kept (<c>DhlUploadRanges</c>) folds
    /// them the same way, letter by letter.
    /// </summary>
    public static string SearchKeyOf(string recipientName, string city)
    {
        var key = $"{recipientName.FoldDiacritics()}{SearchKeySeparator}{city.FoldDiacritics()}";
        return key.Length > SearchKeyMaxLength ? key[..SearchKeyMaxLength] : key;
    }

    /// <summary>
    /// The parcel waits for a person, for <paramref name="reason"/>: beside the order it would have tied to when the
    /// reason names one (<see cref="DhlWaitReason.OrderHasOtherNumber"/>, <see cref="DhlWaitReason.OrderHasParcel"/>), and
    /// beside none for <see cref="DhlWaitReason.NoOrder"/> — the table holds the same rule (<c>CK_DhlParcels_Wait</c>).
    /// </summary>
    /// <exception cref="ArgumentException">The order is missing where the reason names one, or given where it names none;
    /// or the reason is <see cref="DhlWaitReason.UntiedByHand"/> or <see cref="DhlWaitReason.Dismissed"/>, which only
    /// <see cref="Untied"/> and <see cref="Dismiss"/> set: the caller's mistake, never the data's.</exception>
    public void Wait(DhlWaitReason reason, int? orderId)
    {
        if (reason is DhlWaitReason.UntiedByHand or DhlWaitReason.Dismissed)
            throw new ArgumentException(
                "A parcel is untied or set aside by a person, through Untied() or Dismiss(), never by a rule.",
                nameof(reason)
            );
        if ((reason == DhlWaitReason.NoOrder) != (orderId is null))
            throw new ArgumentException(
                $"A parcel waiting for {reason} {(orderId is null ? "names an order" : "names none")}.",
                nameof(orderId)
            );

        WaitReason = reason;
        WaitOrderId = orderId;
    }

    /// <summary>
    /// A person took the parcel off its order(s) — "Eşleşmeyi kaldır": it waits for a person, and every rule of the import
    /// (its tracking number on an order, the ikas number, name, city and amount) passes it by from now on, so a wrong tie
    /// undone stays undone.
    /// </summary>
    public void Untied()
    {
        WaitReason = DhlWaitReason.UntiedByHand;
        WaitOrderId = null;
    }

    /// <summary>
    /// A person sets the parcel aside — "Yok say": it waits for no one, beside no order, and every rule of the import passes
    /// it by (as for <see cref="Untied"/>) while an upload only brings its news. Only a parcel that waits can be set aside:
    /// one tied to orders is untied first.
    /// </summary>
    public Result Dismiss()
    {
        if (WaitReason is null)
            return Result.Failure(OrderTrackingErrors.DhlParcelNotWaiting);

        WaitReason = DhlWaitReason.Dismissed;
        WaitOrderId = null;
        return Result.Success();
    }

    /// <summary>
    /// A person takes a parcel back — "Geri al": it waits for an order again, as a parcel seen for the first time does, so
    /// the next upload tries the import's rules on it.
    /// </summary>
    public Result Restore()
    {
        if (WaitReason != DhlWaitReason.Dismissed)
            return Result.Failure(OrderTrackingErrors.DhlParcelNotDismissed);

        WaitReason = DhlWaitReason.NoOrder;
        WaitOrderId = null;
        return Result.Success();
    }

    /// <summary>The parcel is tied to its order(s): it waits no longer.</summary>
    public void Tied()
    {
        WaitReason = null;
        WaitOrderId = null;
    }

    /// <summary>
    /// Where DHL's row says the parcel is: its sentence, folded (<see cref="OrderSearchText.Compact"/>), else its short word;
    /// one that names nothing known is still on its way. "Geri Geliyor" is home — returned — only with the day the return
    /// reached the sender.
    /// </summary>
    public static CarrierStep StepOf(DhlParcelData data)
    {
        var step =
            Sentences.GetValueOrDefault(OrderSearchText.Compact(data.StatusText))
            ?? ShortWords.GetValueOrDefault(OrderSearchText.Compact(data.ShortStatus))
            ?? CarrierStep.InTransit;
        return step == CarrierStep.ComingBack && data.ReturnedOn is not null ? CarrierStep.Returned : step;
    }

    /// <summary>DHL's sentences, folded, each to its step — every one seen in the exports (October 2026, 1,800 rows).</summary>
    private static readonly Dictionary<string, CarrierStep?> Sentences = Folded(
        ("Teslim Edildi", CarrierStep.Delivered),
        ("Geri Geliyor", CarrierStep.ComingBack),
        ("Teslim Edilemedi", CarrierStep.Undelivered),
        ("Alıcı Adresine Yönlendirildi", CarrierStep.OutForDelivery),
        ("Varış Birimine Ulaştı", CarrierStep.AtBranch),
        ("Transfer Aşamasında", CarrierStep.InTransit)
    );

    /// <summary>DHL's short words, folded, each to its step — what is read when the sentence is not known.</summary>
    private static readonly Dictionary<string, CarrierStep?> ShortWords = Folded(
        ("Teslim", CarrierStep.Delivered),
        ("İade", CarrierStep.ComingBack),
        ("Devir", CarrierStep.Undelivered),
        ("Kuryede", CarrierStep.OutForDelivery),
        ("Şubede", CarrierStep.AtBranch),
        ("Yolda", CarrierStep.InTransit)
    );

    private static Dictionary<string, CarrierStep?> Folded(params (string Text, CarrierStep Step)[] entries) =>
        entries.ToDictionary(e => OrderSearchText.Compact(e.Text), e => (CarrierStep?)e.Step);

    /// <summary>
    /// How far a parcel has come to rest: anywhere on the road (no order between those steps — the latest upload says
    /// where it is), on its way back, delivered, returned. A delivered parcel may still come back as a return; a returned
    /// one goes nowhere.
    /// </summary>
    private static int Reach(CarrierStep step) =>
        step switch
        {
            CarrierStep.ComingBack => 1,
            CarrierStep.Delivered => 2,
            CarrierStep.Returned => 3,
            _ => 0,
        };

    /// <summary>The row as the parcel holds it, to tell whether an update changed any of it.</summary>
    private DhlParcelData Data() =>
        new(
            TrackingNumber,
            ShippedOn,
            Reference,
            RecipientName,
            City,
            DoorAmount,
            StatusText,
            ShortStatus,
            DeliveredOn,
            ReturnStartedOn,
            ReturnedOn,
            Source
        );

    private void Apply(DhlParcelData data)
    {
        TrackingNumber = OrderText.Clean(data.TrackingNumber, TrackingNumberMaxLength) ?? string.Empty;
        ShippedOn = data.ShippedOn;
        Reference = OrderText.Clean(data.Reference, ReferenceMaxLength);
        RecipientName = OrderText.Clean(data.RecipientName, RecipientNameMaxLength) ?? string.Empty;
        City = OrderText.Clean(data.City, CityMaxLength) ?? string.Empty;
        SearchKey = SearchKeyOf(RecipientName, City);
        DoorAmount = decimal.Round(data.DoorAmount, 2, MidpointRounding.AwayFromZero);
        StatusText = OrderText.Clean(data.StatusText, StatusTextMaxLength) ?? string.Empty;
        ShortStatus = OrderText.Clean(data.ShortStatus, ShortStatusMaxLength) ?? string.Empty;
        DeliveredOn = data.DeliveredOn;
        ReturnStartedOn = data.ReturnStartedOn;
        ReturnedOn = data.ReturnedOn;
        Source = OrderText.Clean(data.Source, SourceMaxLength);
        Step = StepOf(data);
    }
}
