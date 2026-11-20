using System.Globalization;
using System.Linq.Expressions;

namespace KuyumSmart.Domain.OrderTracking;

/// <summary>Who the parcel goes to.</summary>
public sealed record OrderCustomer(string Name, string Phone, string City, string District, string AddressLine);

/// <summary>
/// What the tenant decides about an order, whichever channel it came from — never its kind, which is how the order came to
/// be and stays.
/// </summary>
/// <param name="SpecialShipDate">Not to be shipped before this day — the customer asked.</param>
/// <param name="PaymentNoteId">One of the tenant's payment notes ("Görselden sonra havale bekleniyor") — how the payment may still change.</param>
public sealed record OrderTerms(DateOnly? SpecialShipDate, bool IsUrgent, string? Note, int? PaymentNoteId);

/// <summary>The parcel as the carrier knows it.</summary>
/// <param name="ReturnedAt">The day the parcel came back to the tenant — a typed order's; a web order's return is the web shop's status.</param>
public sealed record OrderShipment(
    string? Carrier,
    string? TrackingNumber,
    string? TrackingLink,
    DateTimeOffset? ShippedAt,
    DateTimeOffset? DeliveredAt,
    DateTimeOffset? ReturnedAt = null
);

/// <summary>A DHL parcel as its order takes it (<see cref="TrackedOrder.TakeDhlParcel"/>): its number, its days, its step.</summary>
/// <param name="ReturnedAt">The day the return reached the sender — set only on a parcel at <see cref="CarrierStep.Returned"/>.</param>
/// <param name="StatusText">DHL's sentence, as written.</param>
public sealed record DhlParcelState(
    string TrackingNumber,
    DateTimeOffset ShippedAt,
    DateTimeOffset? DeliveredAt,
    DateTimeOffset? ReturnedAt,
    CarrierStep Step,
    string StatusText
);

/// <summary>An order as the web shop has it now — everything the tenant does not decide itself.</summary>
/// <param name="ChangedAt">When the web shop last changed it — which version of the order this is.</param>
public sealed record ChannelOrder(
    string ExternalOrderId,
    string ExternalOrderNumber,
    DateTimeOffset OrderedAt,
    OrderCustomer Customer,
    IReadOnlyList<OrderLineDraft> Lines,
    decimal ShippingFee,
    decimal Total,
    OrderPaymentMethod? PaymentMethod,
    string? GiftNote,
    string? CustomerNote,
    int CustomerOrderCount,
    TrackedOrderStatus Status,
    OrderShipment Shipment,
    DateTimeOffset? CancelledAt,
    DateTimeOffset? ChangedAt
);

/// <summary>
/// One order on the tenant's tracking panel — taken from a WhatsApp chat, or read from the web shop.
/// </summary>
/// <remarks>
/// <para><b>Two owners, handed over by one mark.</b> The web shop owns a web order — its customer, address, lines,
/// prices, cancellation and parcel — until the order is marked "Güncellendi" (<see cref="MarkedUpdatedAt"/>): the sync
/// rewrites it (<see cref="ApplyChannel"/>) up to then, and from then on the panel owns it, ikas filling only an empty
/// parcel field and still able to cancel it. A hand change to what the web shop owns marks the order itself, so no
/// path leaves a change for the next sync to take back. What the tenant decides — a ship-after date, urgency, its note,
/// the payment note, each line's production stage and "görsele göre punta" — belongs to the panel throughout, and the
/// sync never touches it. An order typed in the panel belongs to the panel whole. A cancelled order stays cancelled:
/// ikas never reopens it.</para>
/// <para><b>A parcel from DHL's export is DHL's</b> (<see cref="DhlParcelId"/>): while the order holds one, neither the sync
/// nor the "Kargo bilgisi" dialog writes its parcel fields or a status read from them — narrower than the mark, which
/// tying a parcel never sets: ikas keeps owning the rest of the order, its cancel included.</para>
/// <para><b>Nothing is written back to the web shop.</b> The panel reads it; WhatsApp orders live only here.</para>
/// <para><b>The search keys are kept current by every change</b> (<see cref="OrderSearchText"/>), one per place the
/// tenant looks an order up by — the customer, the phone, the numbers — and each line's, what is written on the piece,
/// so the search can be narrowed to one of them. A product's name is in none: "Altın Kaplama" is on nearly every piece,
/// and the kind, group and product filters find a product.</para>
/// <para>Not deletable: a mistaken order is cancelled, and its timeline says who did it.</para>
/// </remarks>
public sealed class TrackedOrder : BaseAuditableEntity<int>, ITenantEntity
{
    public const int NameMaxLength = 200;
    public const int PhoneMaxLength = 30;
    public const int PlaceMaxLength = 100;
    public const int AddressMaxLength = 1000;
    public const int NoteMaxLength = 1000;

    public const int CancelNoteMaxLength = NoteMaxLength;

    /// <summary>
    /// The line beside a call-back day — why to call. Short enough that its timeline step (the day, a space, the note) is
    /// never clipped by <see cref="TrackedOrderEvent.DetailMaxLength"/>.
    /// </summary>
    public const int CallBackNoteMaxLength = 300;

    /// <summary>What a cancelled order says when ikas cancelled it (<see cref="SystemCancelReason.ChannelCancelled"/>).</summary>
    public const string ChannelCancelReason = "ikas'ta iptal edildi";

    /// <summary>What an order cancelled before a reason was asked for says (<see cref="SystemCancelReason.Unrecorded"/>).</summary>
    public const string UnrecordedCancelReason = "Neden kaydedilmemiş";

    /// <summary>The reasons a cancelled order may hold that are not on the tenant's list: the system's own, nobody picks them.</summary>
    public static readonly IReadOnlyList<string> SystemCancelReasons = [ChannelCancelReason, UnrecordedCancelReason];

    /// <summary>A system reason in the words the order list and the report show it by.</summary>
    public static string NameOf(SystemCancelReason reason) =>
        reason == SystemCancelReason.ChannelCancelled ? ChannelCancelReason : UnrecordedCancelReason;

    /// <summary>
    /// Whether a name is one of the system's own reasons' words, whatever its case — compared the Turkish way, as the
    /// database compares a tenant's entries, so "İKAS'TA İPTAL EDİLDİ" is the same words.
    /// </summary>
    public static bool IsSystemReasonName(string? name) =>
        name is not null
        && SystemCancelReasons.Any(reason =>
            string.Compare(reason, name.Trim(), new System.Globalization.CultureInfo("tr-TR"), System.Globalization.CompareOptions.IgnoreCase) == 0
        );

    /// <summary>The system reason a name stands for, or null when it is none of them — a tenant's own reason.</summary>
    public static SystemCancelReason? SystemReasonNamed(string? name) =>
        name == ChannelCancelReason ? SystemCancelReason.ChannelCancelled
        : name == UnrecordedCancelReason ? SystemCancelReason.Unrecorded
        : null;

    public const int ExternalIdMaxLength = 64;
    public const int CarrierMaxLength = 100;
    public const int TrackingNumberMaxLength = 100;
    public const int TrackingLinkMaxLength = 500;

    /// <summary>DHL's sentence (<c>GONDERI DURUM ACIKLAMA</c>) — "Alıcı Adresine Yönlendirildi" is the longest seen.</summary>
    public const int CarrierStatusTextMaxLength = 100;

    /// <summary>The carrier an order holding a parcel of DHL's export names.</summary>
    public const string DhlCarrier = "DHL eCommerce";

    public const int CustomerSearchKeyMaxLength = NameMaxLength;
    public const int CustomerKeyMaxLength = PhoneMaxLength + 1 + CustomerSearchKeyMaxLength;

    /// <summary>The customer's key: the phone as stored, then the name folded — case, marks and spacing ignored.</summary>
    public static string KeyOf(string name, string phone) =>
        OrderText.Fit($"{phone.Trim()}|{OrderSearchText.Compact(name)}", CustomerKeyMaxLength);

    /// <summary>
    /// The key names a person: it carries a phone. A name alone is no one — two web orders of one name and no phone may be
    /// two people — so a key without a phone, or no key at all (an order saved before customers had keys), joins no orders.
    /// </summary>
    public static bool KeyNamesAPerson(string key) => key != "" && !key.StartsWith('|');

    public const int PhoneSearchKeyMaxLength = 2 * PhoneMaxLength + 1;
    public const int NumberSearchKeyMaxLength = 2 * ExternalIdMaxLength + TrackingNumberMaxLength;

    public int TenantId { get; set; }

    /// <summary>The tenant's own order number, counting from 1 across both channels.</summary>
    public int Number { get; private set; }

    public OrderChannel Channel { get; private set; }

    public OrderKind Kind { get; private set; }

    public TrackedOrderStatus Status { get; private set; }

    /// <summary>The web shop's id for the order. Null for one typed in the panel.</summary>
    public string? ExternalOrderId { get; private set; }

    /// <summary>The order number the web shop shows ("1001").</summary>
    public string? ExternalOrderNumber { get; private set; }

    public DateTimeOffset OrderedAt { get; private set; }

    public string CustomerName { get; private set; } = string.Empty;

    public string Phone { get; private set; } = string.Empty;

    public string City { get; private set; } = string.Empty;

    public string District { get; private set; } = string.Empty;

    public string AddressLine { get; private set; } = string.Empty;

    /// <summary>How many orders the customer has placed with the tenant, this one included.</summary>
    public int CustomerOrderCount { get; private set; }

    /// <summary>The order this one was made from — the returned order a resend follows, the delivered one a repair does.</summary>
    public int? SourceOrderId { get; private set; }

    /// <summary>The WhatsApp customer this order is for. A web order's is null: its customer is the web shop's.</summary>
    public int? CustomerId { get; private set; }

    public WhatsAppCustomer? Customer { get; private set; }

    /// <summary>
    /// Who the customer is, for their earlier orders and returns: the phone and the name, folded
    /// (<see cref="KeyOf"/>) — Ünal Bey: "telefon numarası, isim … aynıysa aynı kişidir". Two Ahmet Yılmaz on two
    /// phones are two people, and so are two names on one family phone.
    /// </summary>
    public string CustomerKey { get; private set; } = string.Empty;

    public OrderPaymentMethod? PaymentMethod { get; private set; }

    /// <summary>
    /// The tenant's payment note on the order (<see cref="OrderPaymentNote"/>), by id: renamed in the list, it reads
    /// renamed here. A note the list has since retired stays.
    /// </summary>
    public int? PaymentNoteId { get; private set; }

    /// <summary>Whether a WhatsApp order's money is in. Null on a web order, and on one nobody said it of.</summary>
    public OrderPaymentStatus? PaymentStatus { get; private set; }

    public decimal ShippingFee { get; private set; }

    public decimal Total { get; private set; }

    /// <summary>
    /// What DHL collects at the door of a WhatsApp order paid by bank transfer — "kalan tahsilat": nothing when the whole
    /// amount came by transfer, the rest when a part did. Held by such an order and by no other, never by a web order
    /// whatever its method (ikas's <c>MONEY_ORDER</c> too), and between 0 and <see cref="Total"/>; the table refuses
    /// anything else (<c>CK_TrackedOrders_RemainingCollection</c>). What any order expects at the door is
    /// <see cref="ExpectedDoorAmount"/>.
    /// </summary>
    public decimal? RemainingCollection { get; private set; }

    public string? GiftNote { get; private set; }

    /// <summary>The customer's own note on a web order.</summary>
    public string? CustomerNote { get; private set; }

    /// <summary>The tenant's note: "kargo öncesi görsel atılacak".</summary>
    public string? Note { get; private set; }

    public DateOnly? SpecialShipDate { get; private set; }

    public bool IsUrgent { get; private set; }

    public string? Carrier { get; private set; }

    public string? TrackingNumber { get; private set; }

    public string? TrackingLink { get; private set; }

    public DateTimeOffset? ShippedAt { get; private set; }

    public DateTimeOffset? DeliveredAt { get; private set; }

    /// <summary>
    /// The parcel of DHL's export the order holds (<see cref="TakeDhlParcel"/>) — at most one; a parcel may be held by
    /// several orders, the customer's two sent in one box. While it is held the parcel fields above are DHL's, locked
    /// against the sync and the dialog.
    /// </summary>
    public int? DhlParcelId { get; private set; }

    /// <summary>Where DHL says the parcel is — finer than <see cref="Status"/>. Held exactly while <see cref="DhlParcelId"/> is.</summary>
    public CarrierStep? CarrierStep { get; private set; }

    /// <summary>DHL's sentence, shown beside the status as written: "DHL: Teslim Edilemedi".</summary>
    public string? CarrierStatusText { get; private set; }

    /// <summary>When DHL's step or sentence last changed — the day the screen shows beside the sentence.</summary>
    public DateTimeOffset? CarrierStatusAt { get; private set; }

    /// <summary>
    /// The order's one call-back day — the plan, set and moved in place, closed by a call or given up. "Aranacaklar" lists
    /// the order for it, and the row shows the day, lit from that day on.
    /// </summary>
    public DateOnly? CallBackOn { get; private set; }

    /// <summary>
    /// Why to call on <see cref="CallBackOn"/>, in the words of whoever set it — optional. Held by an order with a
    /// call-back day and by no other: it goes with the day, and the table refuses it alone
    /// (<c>CK_TrackedOrders_CallBackNote</c>).
    /// </summary>
    public string? CallBackNote { get; private set; }

    /// <summary>The day a typed order's parcel came back. A web order's return is read from the web shop's status.</summary>
    public DateTimeOffset? ReturnedAt { get; private set; }

    public DateTimeOffset? CancelledAt { get; private set; }

    /// <summary>
    /// Why the order was cancelled — one of the tenant's own reasons (<see cref="OrderCancelReason"/>), by id, so the
    /// order list filters by it and the report counts it exactly, and a rename follows it. Beside
    /// <see cref="CancelSystemReason"/>, never with it: every cancelled order holds one of the two and no other order
    /// holds either, and the table refuses anything else (<c>CK_TrackedOrders_CancelReason</c>).
    /// </summary>
    public int? CancelReasonId { get; private set; }

    /// <summary>Why the order was cancelled when nobody picked a reason: ikas cancelled it, or it is older than the question.</summary>
    public SystemCancelReason? CancelSystemReason { get; private set; }

    /// <summary>What the tenant wrote beside the reason — free text, optional, held only by a cancelled
    /// order.</summary>
    public string? CancelNote { get; private set; }

    /// <summary>
    /// When the tenant marked the order "Güncellendi" — it changed after it was taken, and a web order so marked is the
    /// panel's from then on. Set once (the first moment stays), cleared only by switching the mark off
    /// (<see cref="SetMarkedUpdated"/>).
    /// </summary>
    public DateTimeOffset? MarkedUpdatedAt { get; private set; }

    /// <summary>When the web shop last changed the order, as of the version taken. Null for one typed in the panel.</summary>
    public DateTimeOffset? ChannelChangedAt { get; private set; }

    /// <summary>
    /// The web shop's own status of the order, as of the latest sync turn — marked or not, whatever <see cref="Status"/>
    /// the panel holds: a web order cancelled in the panel is still to be cancelled in ikas while this is not
    /// <see cref="TrackedOrderStatus.Cancelled"/>. Null for one typed in the panel.
    /// </summary>
    public TrackedOrderStatus? ChannelStatus { get; private set; }

    /// <summary>When the tenant said this order is not a duplicate of an earlier one, so it is not offered as one again. Null until then.</summary>
    public DateTimeOffset? DuplicateDismissedAt { get; private set; }

    /// <summary>
    /// When the order's latest timeline step was taken — the list's "Son işlem", kept here so the list can sort and filter
    /// by it. Not <see cref="BaseAuditableEntity{T}.LastModified"/>: that moves when a new order recounts the customer's
    /// older ones, and stays put when a piece changes stage, the most common change of all.
    /// </summary>
    public DateTimeOffset LastActivityAt { get; private set; }

    /// <summary>The customer's name, folded for the search.</summary>
    public string CustomerSearchKey { get; private set; } = string.Empty;

    /// <summary>The phone as stored and as dialled at home: "905321112233|05321112233".</summary>
    public string PhoneSearchKey { get; private set; } = string.Empty;

    /// <summary>The tenant's order number, the web shop's, and the parcel's tracking number.</summary>
    public string NumberSearchKey { get; private set; } = string.Empty;

    public ICollection<TrackedOrderLine> Lines { get; private set; } = [];

    public ICollection<TrackedOrderCall> Calls { get; private set; } = [];

    public ICollection<TrackedOrderEvent> Events { get; private set; } = [];

    /// <summary>Typed in the panel — the panel owns all of it.</summary>
    public bool IsManual => ExternalOrderId is null;

    /// <summary>The tenant marked the order "Güncellendi" (<see cref="MarkedUpdatedAt"/>).</summary>
    public bool IsMarkedUpdated => MarkedUpdatedAt is not null;

    /// <summary>The order holds a parcel of DHL's export (<see cref="DhlParcelId"/>), and its parcel fields are DHL's.</summary>
    public bool HoldsDhlParcel => DhlParcelId is not null;

    private TrackedOrder() { }

    /// <summary>
    /// An order taken from a chat, typed in the panel — always a WhatsApp order: a web order comes only by the sync. A new
    /// sale, or — "Tamir / bakım gönder" — a repair of a delivered order, linked to it.
    /// </summary>
    /// <param name="remainingCollection">
    /// What is left to collect at the door of an order paid by bank transfer (<see cref="RemainingCollection"/>); none
    /// stores 0. Refused for an order paid any other way.
    /// </param>
    public static Result<TrackedOrder> Enter(
        int number,
        DateTimeOffset orderedAt,
        OrderCustomer customer,
        OrderTerms terms,
        OrderPaymentMethod? paymentMethod,
        decimal shippingFee,
        string? giftNote,
        IReadOnlyList<OrderLineDraft> lines,
        int customerOrderCount,
        DateTimeOffset now,
        OrderPaymentStatus? paymentStatus = null,
        TrackedOrder? repairOf = null,
        decimal? remainingCollection = null
    )
    {
        if (repairOf?.CanRepair() is { IsFailure: true } refused)
            return Result.Failure<TrackedOrder>(refused.Error);

        var order = Typed(repairOf is null ? OrderKind.NewSale : OrderKind.Repair, repairOf?.Id, number, orderedAt);
        order.CustomerOrderCount = customerOrderCount;
        order.SetCustomer(customer);
        order.SetTerms(terms);
        order.SetPayment(paymentMethod, shippingFee, giftNote);
        order.PaymentStatus = paymentStatus;
        var entered = order.WithLines(lines, now);
        return entered.SettleRemainingCollection(remainingCollection) is { IsFailure: true } refusedRemainder
            ? Result.Failure<TrackedOrder>(refusedRemainder.Error)
            : entered;
    }

    /// <summary>
    /// The customer's name and phone set right from another order of theirs — a misspelt name, a wrong digit. The address
    /// stays this order's own: the same customer may send to another door.
    /// </summary>
    public Result CorrectCustomer(string name, string phone, DateTimeOffset now)
    {
        if (!IsManual)
            return Result.Failure(OrderTrackingErrors.ChannelOwned);

        var before = Parts();
        SetCustomer(new OrderCustomer(name, phone, City, District, AddressLine));
        RecordEdit(before, now);
        RefreshSearchKey();
        return Result.Success();
    }

    /// <summary>
    /// The customer's purchases counted again — an order joined another customer, or left one. No step of its own: a
    /// count is derived.
    /// </summary>
    public void CountAs(int customerOrderCount) => CustomerOrderCount = customerOrderCount;

    /// <summary>Only a returned order is sent again — asked before a number is taken for the copy.</summary>
    public Result CanResend() =>
        Status == TrackedOrderStatus.Returned ? Result.Success() : Result.Failure(OrderTrackingErrors.NotReturned);

    /// <summary>The order is this customer's — set before the record has an id when both are new.</summary>
    public void BelongTo(WhatsAppCustomer customer)
    {
        Customer = customer;
        CustomerId = customer.Id == 0 ? null : customer.Id;
    }

    /// <summary>
    /// Only a typed order opened by mistake is deleted: cancelled first, so a slip of the finger loses nothing. A web
    /// order is the web shop's: it stays in ikas, and a row that is gone is taken again by the sync as soon as ikas
    /// changes the order — as it does when the tenant cancels it there, which a cancel here still waits for.
    /// </summary>
    public Result CanDelete()
    {
        if (!IsManual)
            return Result.Failure(OrderTrackingErrors.ChannelOwned);
        return Status == TrackedOrderStatus.Cancelled
            ? Result.Success()
            : Result.Failure(OrderTrackingErrors.NotCancelled);
    }

    /// <summary>
    /// "Çakışma": the panel has closed the order — cancelled or returned — while the web shop has closed it neither way
    /// (<see cref="ChannelStatus"/>): ikas still has the order open, or its parcel has left, shipped or delivered. The
    /// panel never writes to ikas, so the tenant owes the close there either way — and ikas has no cancel for a paid or
    /// shipped order, it is refunded, which ikas reads as Returned. For a cancel whose parcel has left there is also a
    /// parcel to stop. Two answers are no conflict because nothing is left to do: ikas has it returned (a refund — and a
    /// returned order is not cancelled there, so the flag of a cancel could never go), and ikas cancelled it. Never a
    /// typed order for that: it has no web shop.
    /// </summary>
    /// <remarks>
    /// One rule, written once: the list's "Çakışmalar" filter reads it as the query, a row asks it of the order
    /// (<see cref="HasChannelConflict"/>) — computed, never stored, so a cancel, a reopen or a sync turn cannot leave it
    /// stale. A web order whose ikas status is not read yet (null) counts: the close there is not known to be made.
    /// An order still on its way (Open, Shipped, Delivered) is no conflict whatever ikas says: the panel is only further
    /// along, and ikas catches up when its parcel does. A parcel of DHL's export is the other conflict
    /// (<see cref="InDhlConflict"/>): another question, asked in another place, so never folded into this one.
    /// </remarks>
    public static readonly Expression<Func<TrackedOrder, bool>> InChannelConflict = o =>
        (o.Status == TrackedOrderStatus.Cancelled || o.Status == TrackedOrderStatus.Returned)
        && o.Channel == OrderChannel.Web
        && o.ChannelStatus != TrackedOrderStatus.Cancelled
        && o.ChannelStatus != TrackedOrderStatus.Returned;

    private static readonly Func<TrackedOrder, bool> InChannelConflictNow = InChannelConflict.Compile();

    /// <summary>The order is in conflict with the web shop (<see cref="InChannelConflict"/>).</summary>
    public bool HasChannelConflict => InChannelConflictNow(this);

    /// <summary>
    /// "DHL çakışma": the panel has cancelled the order, of either channel, while it holds a parcel of DHL's export
    /// (<see cref="DhlParcelId"/>) — the parcel left after all, and there is a parcel to stop, or one that came back to take
    /// the match off. A different question from <see cref="InChannelConflict"/>: its answer is with DHL and the Kargolar
    /// page, not in ikas, and a web order may be in both.
    /// </summary>
    /// <remarks>Computed, never stored, like the other: untying the parcel or reopening the order clears it.</remarks>
    public static readonly Expression<Func<TrackedOrder, bool>> InDhlConflict = o =>
        o.Status == TrackedOrderStatus.Cancelled && o.DhlParcelId != null;

    private static readonly Func<TrackedOrder, bool> InDhlConflictNow = InDhlConflict.Compile();

    /// <summary>The order is cancelled while it holds a parcel of DHL's export (<see cref="InDhlConflict"/>).</summary>
    public bool HasDhlConflict => InDhlConflictNow(this);

    /// <summary>
    /// The order takes part in "Mükerrer olabilir": a new sale — a resend or a repair is a deliberate copy of its source —
    /// neither cancelled nor returned (a re-order after a return is no mistake), and not dismissed by the tenant
    /// (<see cref="DismissDuplicate"/>).
    /// </summary>
    /// <remarks>
    /// One rule, written once: the duplicate rule reads it as the query (<c>OrderDuplicates</c>), and the save asks it of
    /// an order as it was and as it is, so the open pages count the duplicates again only when an order joined or left
    /// them (<c>OrderChangeInterceptor</c>). The order's own columns only: the save has nothing else of the order as it
    /// was.
    /// </remarks>
    public static readonly Expression<Func<TrackedOrder, bool>> InDuplicateRule = o =>
        o.Kind == OrderKind.NewSale
        && o.Status != TrackedOrderStatus.Cancelled
        && o.Status != TrackedOrderStatus.Returned
        && o.DuplicateDismissedAt == null;

    private static readonly Func<TrackedOrder, bool> InDuplicateRuleNow = InDuplicateRule.Compile();

    /// <summary>The order takes part in the duplicate rule (<see cref="InDuplicateRule"/>).</summary>
    public bool IsInDuplicateRule => InDuplicateRuleNow(this);

    /// <summary>
    /// The order is a purchase of its customer's: any order they placed that was not cancelled, whichever channel it came
    /// by — a resend after a return is one (the customer was sent the piece twice, and took it or sent it back), a repair
    /// is not (free, and the same piece again). A returned order still counts: it was placed, and it came back.
    /// </summary>
    public static readonly Expression<Func<TrackedOrder, bool>> CountsAsPurchase = o =>
        o.Kind != OrderKind.Repair && o.Status != TrackedOrderStatus.Cancelled;

    private static readonly Func<TrackedOrder, bool> CountsAsPurchaseNow = CountsAsPurchase.Compile();

    /// <summary>The order is a purchase of its customer's (<see cref="CountsAsPurchase"/>).</summary>
    public bool IsPurchase => CountsAsPurchaseNow(this);

    /// <summary>
    /// Only a cancelled order is reopened, and not one the web shop cancelled too: reopened here, the sync's next turn
    /// would take ikas's cancel and close it again.
    /// </summary>
    public Result CanReopen()
    {
        if (Status != TrackedOrderStatus.Cancelled)
            return Result.Failure(OrderTrackingErrors.NotCancelledToReopen);
        return ChannelStatus == TrackedOrderStatus.Cancelled
            ? Result.Failure(OrderTrackingErrors.ChannelCancelled)
            : Result.Success();
    }

    /// <summary>
    /// "Siparişi geri aç": a cancel taken back — by mistake, or because ikas has sent the parcel after all. The order
    /// stands where it would have stood never cancelled: a typed order where its parcel says, a web order where the web
    /// shop says (<see cref="ChannelStatus"/>), a marked one the further of that and its parcel — the reading
    /// <see cref="TakeOverMark"/> gives it. No mark is needed: the web shop stays the one that says.
    /// </summary>
    public Result Reopen(DateTimeOffset now)
    {
        if (CanReopen() is { IsFailure: true } refused)
            return refused;

        Status = StatusWhenReopened();
        CancelledAt = null;
        CancelReasonId = null;
        CancelSystemReason = null;
        CancelNote = null;
        Record(TrackedOrderEventKind.Reopened, detail: null, now);
        return Result.Success();
    }

    private TrackedOrderStatus StatusWhenReopened()
    {
        // DHL's parcel says where the order stands, whichever channel: neither ikas's status nor the mark is asked.
        if (IsManual || HoldsDhlParcel)
            return StatusOf(Parcel());
        if (IsMarkedUpdated)
            return Further(StatusOf(Parcel()), ChannelStatus ?? TrackedOrderStatus.Open);
        // An unmarked web order is the web shop's whole: what the sync's next turn would set. Null — a web order read
        // before the tenant's status was kept — has only its parcel to go by.
        return ChannelStatus ?? StatusOf(Parcel());
    }

    /// <summary>Only a delivered order comes back for a repair — asked before a number is taken for it.</summary>
    public Result CanRepair() =>
        Status == TrackedOrderStatus.Delivered ? Result.Success() : Result.Failure(OrderTrackingErrors.NotDelivered);

    /// <summary>
    /// A returned order sent again: a new WhatsApp order of the same customer and pieces — copied as they are, with no
    /// stage — the source's prices and shipping fee, the money awaited by transfer ("arasında havale yaptı"). The source
    /// stays returned: the DHL matching finds two parcels, one each.
    /// </summary>
    public static Result<TrackedOrder> ResendOf(
        TrackedOrder source,
        int number,
        int customerOrderCount,
        DateTimeOffset now
    )
    {
        if (source.CanResend() is { IsFailure: true } refused)
            return Result.Failure<TrackedOrder>(refused.Error);

        var order = Typed(OrderKind.ResendAfterReturn, source.Id, number, orderedAt: now);
        order.CustomerOrderCount = customerOrderCount;
        order.SetCustomer(source.Recipient());
        order.SetPayment(OrderPaymentMethod.BankTransfer, source.ShippingFee, source.GiftNote);
        order.PaymentStatus = OrderPaymentStatus.Awaiting;
        // Paid by transfer: the whole amount is awaited, so nothing is left for the door.
        order.RemainingCollection = 0m;
        return order.WithLines([.. source.Lines.OrderBy(l => l.Id).Select(TrackedOrderLine.DraftOf)], now);
    }

    /// <summary>A WhatsApp order as it is first typed: open, of a kind it keeps, following the order it was made from.</summary>
    private static TrackedOrder Typed(OrderKind kind, int? sourceOrderId, int number, DateTimeOffset orderedAt) =>
        new()
        {
            Number = number,
            Channel = OrderChannel.WhatsApp,
            Status = TrackedOrderStatus.Open,
            Kind = kind,
            SourceOrderId = sourceOrderId,
            OrderedAt = orderedAt,
        };

    /// <summary>The first pieces of a typed order, its total, and the step that made it.</summary>
    private TrackedOrder WithLines(IReadOnlyList<OrderLineDraft> lines, DateTimeOffset now)
    {
        Lines = [.. lines.Select(TrackedOrderLine.From)];
        Total = Lines.Sum(l => l.LineTotal) + ShippingFee;
        Record(TrackedOrderEventKind.Created, detail: null, now);
        RefreshSearchKey();
        return this;
    }

    /// <summary>A web order seen for the first time.</summary>
    public static TrackedOrder Import(int number, ChannelOrder source, DateTimeOffset now)
    {
        var order = new TrackedOrder
        {
            Number = number,
            Channel = OrderChannel.Web,
            Kind = OrderKind.NewSale,
            ExternalOrderId = source.ExternalOrderId,
        };
        order.TakeChannel(source, now);
        order.Record(TrackedOrderEventKind.Created, detail: null, now);
        order.RefreshSearchKey();
        return order;
    }

    /// <summary>
    /// The web shop's current version of the order, and says whether anything changed. Unmarked, the order takes all the
    /// web shop owns (<see cref="TakeChannel"/>); marked "Güncellendi", only what a mark leaves to it
    /// (<see cref="TakeOverMark"/>). Either way it keeps what the tenant decided, a cancelled order stays cancelled,
    /// and the web shop's own status is kept in <see cref="ChannelStatus"/>. The step it records names what the change
    /// was about (<see cref="ChannelParts"/>), never the old values: a customer's previous phone or address is not kept
    /// in the order's history.
    /// </summary>
    /// <remarks>
    /// <para>The same version read again records no step even when the pieces now read differently: the tenant filed a
    /// variant type anew and the order was read again, but the web shop changed nothing, and its history says only what
    /// it did.</para>
    /// <para>A turn that changes only <see cref="ChannelStatus"/> or <see cref="ChannelChangedAt"/> — ikas catching up with
    /// a cancel made in the panel, a version that changed nothing the order shows — returns false and records no step;
    /// both are written all the same.</para>
    /// </remarks>
    public bool ApplyChannel(ChannelOrder source, DateTimeOffset now)
    {
        var before = Parts();
        var statusBefore = Status;
        var cancelledAt = CancelledAt;
        var (cancelReasonId, systemReason) = (CancelReasonId, CancelSystemReason);
        var cancelNote = CancelNote;
        var sameVersion = source.ChangedAt is not null && source.ChangedAt == ChannelChangedAt;
        if (IsMarkedUpdated)
        {
            TakeOverMark(source, now);
        }
        else
        {
            TakeChannel(source, now);
            // Cancelled in the panel, or by ikas before: ikas reopening it is not taken.
            if (statusBefore == TrackedOrderStatus.Cancelled)
                (Status, CancelledAt, CancelReasonId, CancelSystemReason, CancelNote) = (
                    TrackedOrderStatus.Cancelled,
                    cancelledAt,
                    cancelReasonId,
                    systemReason,
                    cancelNote
                );
        }
        var changed = ChangedSince(before);
        if (changed.Count == 0)
            return false;

        // A new status is its own step; whatever else came with it — the address, the pieces — is named beside it.
        if (!sameVersion && statusBefore != Status)
        {
            Record(TrackedOrderEventKind.ShipmentUpdated, Status.ToString(), now);
            changed.Remove("Parcel");
        }
        if (!sameVersion && changed.Count > 0)
            Record(TrackedOrderEventKind.ChannelUpdated, string.Join(',', changed), now);
        RefreshSearchKey();
        return true;
    }

    /// <summary>
    /// The "Güncelle" form saved, on an order of either channel: who, what and how. Each line keeps its production stage
    /// when its <paramref name="lineIds"/> entry names it.
    /// </summary>
    /// <param name="lineIds">The existing line each draft replaces, in the drafts' order; null for a new line.</param>
    /// <param name="total">
    /// A web order's total as the tenant gives it — the web shop's figure, never its pieces summed; none keeps it. Ignored
    /// on a WhatsApp order, whose total is its pieces and shipping.
    /// </param>
    /// <param name="markUpdated">
    /// The form's "Güncellendi" switch. A WhatsApp order takes it as it is. A web order the save changes in what the web
    /// shop owns is marked whatever it says — unmarked, the next sync would silently take the change back; any other save
    /// (the terms alone, or nothing) reads the switch, and so can hand a web order back to ikas. The form opens on the
    /// order's own mark, so a switch left alone keeps it.
    /// </param>
    /// <param name="remainingCollection">
    /// What is left to collect at the door of a WhatsApp order paid by bank transfer (<see cref="RemainingCollection"/>);
    /// none keeps what the order holds — 0 on an order that has just become a transfer. Refused for any other order.
    /// </param>
    public Result Edit(
        OrderCustomer customer,
        OrderTerms terms,
        OrderPaymentMethod? paymentMethod,
        decimal shippingFee,
        string? giftNote,
        IReadOnlyList<OrderLineDraft> lines,
        IReadOnlyList<int?> lineIds,
        DateTimeOffset now,
        OrderPaymentStatus? paymentStatus,
        DateTimeOffset? orderedAt,
        decimal? total,
        bool markUpdated,
        decimal? remainingCollection = null
    )
    {
        if (Status == TrackedOrderStatus.Cancelled)
            return Result.Failure(OrderTrackingErrors.Cancelled);

        var before = Parts();
        var channelBefore = ChannelParts();
        // The day the customer wrote, set right: a step of the edit like any other part ("Order").
        if (orderedAt is { } placed)
            OrderedAt = placed;
        var kept = Lines.ToDictionary(l => l.Id);
        var next = new List<TrackedOrderLine>(lines.Count);
        for (var i = 0; i < lines.Count; i++)
        {
            if (lineIds[i] is { } id && kept.Remove(id, out var existing))
            {
                existing.Apply(lines[i]);
                next.Add(existing);
            }
            else
            {
                next.Add(TrackedOrderLine.From(lines[i]));
            }
        }

        foreach (var removed in kept.Values)
            Lines.Remove(removed);
        foreach (var line in next.Where(l => !Lines.Contains(l)))
            Lines.Add(line);

        SetCustomer(customer);
        SetTerms(terms);
        SetPayment(paymentMethod, shippingFee, giftNote);
        PaymentStatus = paymentStatus;
        Total = IsManual ? Lines.Sum(l => l.LineTotal) + ShippingFee : total ?? Total;
        if (SettleRemainingCollection(remainingCollection) is { IsFailure: true } refused)
            return refused;
        RecordEdit(before, now);
        RefreshSearchKey();
        // Only what the web shop owns marks a web order: the terms — urgency, the ship-after day, the tenant's notes — and
        // whether the money came are the tenant's whatever the mark says, and the sync never touches them (as in the
        // drawer, EditTerms and ChangePayment). Any other save reads the switch, which the form opens on the order's own
        // mark.
        if (!IsManual && !ChannelParts().SequenceEqual(channelBefore))
            MarkByHand(now);
        else
            SetMarkedUpdated(markUpdated, now);
        return Result.Success();
    }

    /// <summary>
    /// What the tenant decides about any order, saved where it is read, and a WhatsApp order's gift note with it. Marks
    /// nothing: the sync never touches what the tenant decides.
    /// </summary>
    /// <param name="giftNote">
    /// A WhatsApp order's gift note, the tenant's, edited with the other notes. Ignored on a web order: there it is
    /// what the customer wrote in the web shop, changed only in the form (<see cref="Edit"/>), which marks the order —
    /// and the sync may have changed it since the drawer read it.
    /// </param>
    public Result EditTerms(OrderTerms terms, string? giftNote, DateTimeOffset now)
    {
        if (Status == TrackedOrderStatus.Cancelled)
            return Result.Failure(OrderTrackingErrors.Cancelled);

        var before = Parts();
        SetTerms(terms);
        if (IsManual)
            GiftNote = OrderText.Clean(giftNote, NoteMaxLength);
        RecordEdit(before, now);
        RefreshSearchKey();
        return Result.Success();
    }

    /// <summary>
    /// The "Güncellendi" switch: on stamps <paramref name="now"/> when the order is not marked yet, off clears the mark
    /// when it is set — each a step of its own; a switch that changes nothing records nothing. A cancelled order is
    /// past marking.
    /// </summary>
    public Result SetMarkedUpdated(bool marked, DateTimeOffset now)
    {
        if (Status == TrackedOrderStatus.Cancelled)
            return Result.Failure(OrderTrackingErrors.Cancelled);

        if (marked && MarkedUpdatedAt is null)
        {
            MarkedUpdatedAt = now;
            Record(TrackedOrderEventKind.OrderMarkedUpdated, detail: null, now);
        }
        else if (!marked && MarkedUpdatedAt is not null)
        {
            MarkedUpdatedAt = null;
            Record(TrackedOrderEventKind.OrderUnmarkedUpdated, detail: null, now);
        }
        return Result.Success();
    }

    /// <summary>
    /// "Bu mükerrer değil", or taken back: dismissed, the order neither is offered as a possible duplicate nor makes
    /// another one so (<see cref="DuplicateDismissedAt"/>) — each a step of its own; one that changes nothing records
    /// nothing. Any order may be dismissed: a cancelled or returned one no longer counts anyway, and the tenant's word
    /// on it stays for when it would.
    /// </summary>
    public void DismissDuplicate(bool dismissed, DateTimeOffset now)
    {
        if (dismissed && DuplicateDismissedAt is null)
        {
            DuplicateDismissedAt = now;
            Record(TrackedOrderEventKind.DuplicateDismissed, detail: null, now);
        }
        else if (!dismissed && DuplicateDismissedAt is not null)
        {
            DuplicateDismissedAt = null;
            Record(TrackedOrderEventKind.DuplicateRestored, detail: null, now);
        }
    }

    /// <summary>
    /// A web order the tenant changed by hand marks itself: from then on ikas no longer rewrites it. Not for a typed
    /// order (it is the panel's whole) and not twice (the first moment stays).
    /// </summary>
    private void MarkByHand(DateTimeOffset now)
    {
        if (!IsManual)
            SetMarkedUpdated(true, now);
    }

    /// <summary>
    /// Moves one line to a production stage, or clears it — the drawer's; the rule is <see cref="SetLinesStage"/>'s, so
    /// clearing a piece that holds only a deleted stage's name is a step too.
    /// </summary>
    public Result SetLineStage(int lineId, int? stageId, string? stageName, DateTimeOffset now) =>
        Lines.Any(l => l.Id == lineId)
            ? SetLinesStage([lineId], stageId, stageName, now)
            : Result.Failure(OrderTrackingErrors.LineNotFound);

    /// <summary>
    /// An order's payment, changed where it is read — "Havale bekleniyor", then "geldi" — as one step when it differs. A
    /// web order whose method so changes is marked (<see cref="MarkByHand"/>): the method is the web shop's, which the
    /// next sync would otherwise write back. Whether the money came is the tenant's own record, and marks nothing.
    /// </summary>
    /// <param name="remainingCollection">
    /// What is left to collect at the door of a WhatsApp order paid by bank transfer (<see cref="RemainingCollection"/>);
    /// none keeps what the order holds — 0 on an order that has just become a transfer. Refused for any other order.
    /// </param>
    public Result ChangePayment(
        OrderPaymentMethod? method,
        OrderPaymentStatus? status,
        DateTimeOffset now,
        decimal? remainingCollection = null
    )
    {
        if (Status == TrackedOrderStatus.Cancelled)
            return Result.Failure(OrderTrackingErrors.Cancelled);

        var before = Parts();
        var channelBefore = ChannelParts();
        PaymentMethod = method;
        PaymentStatus = status;
        if (SettleRemainingCollection(remainingCollection) is { IsFailure: true } refused)
            return refused;
        if (RecordEdit(before, now) && !ChannelParts().SequenceEqual(channelBefore))
            MarkByHand(now);
        return Result.Success();
    }

    /// <summary>
    /// What is left to collect at the door of a bank-transfer order set — "750 TL havale etti, kalanı kapıda" — as one
    /// step when it differs. Only a WhatsApp order paid by bank transfer has one, and it is no more than the order's
    /// total (0 up to it).
    /// </summary>
    public Result SetRemainingCollection(decimal amount, DateTimeOffset now)
    {
        if (Status == TrackedOrderStatus.Cancelled)
            return Result.Failure(OrderTrackingErrors.Cancelled);

        var before = Parts();
        if (SettleRemainingCollection(amount) is { IsFailure: true } refused)
            return refused;
        RecordEdit(before, now);
        return Result.Success();
    }

    /// <summary>
    /// What the carrier is to collect at the door: the whole total of a cash or card-at-the-door order, what is left of a
    /// bank-transfer order (<see cref="RemainingCollection"/>), nothing of one paid by card ahead. Null when the order
    /// does not say how it is paid — or says "other" — and so nothing is known of its door.
    /// </summary>
    public decimal? ExpectedDoorAmount() => ExpectedDoorAmountOf(PaymentMethod, Total, RemainingCollection);

    /// <summary>
    /// <see cref="ExpectedDoorAmountOf"/> as an expression a database can run, for a question asked of many orders at once
    /// (the Kargolar list's "tutarı uyuşmayan"). The rule is written twice; <c>RemainingCollectionTests</c> reads every
    /// payment method through both, so a change to one that misses the other fails there.
    /// </summary>
    public static Expression<Func<TrackedOrder, decimal?>> ExpectedDoorAmountExpression { get; } =
        order =>
            order.PaymentMethod == OrderPaymentMethod.CashOnDelivery
            || order.PaymentMethod == OrderPaymentMethod.CardOnDelivery
                ? order.Total
                : order.PaymentMethod == OrderPaymentMethod.BankTransfer
                    ? order.RemainingCollection
                    : order.PaymentMethod == OrderPaymentMethod.CreditCard
                        ? 0m
                        : null;

    /// <summary><see cref="ExpectedDoorAmount"/> from the three columns it reads, for a read that has not loaded the order.</summary>
    public static decimal? ExpectedDoorAmountOf(
        OrderPaymentMethod? paymentMethod,
        decimal total,
        decimal? remainingCollection
    ) =>
        paymentMethod switch
        {
            OrderPaymentMethod.CashOnDelivery or OrderPaymentMethod.CardOnDelivery => total,
            OrderPaymentMethod.BankTransfer => remainingCollection,
            OrderPaymentMethod.CreditCard => 0m,
            _ => null,
        };

    /// <summary>
    /// Brings <see cref="RemainingCollection"/> to what the order's payment says: held exactly by a WhatsApp order paid by
    /// bank transfer — the amount asked, else the one it already holds, else 0 — and by no other, which clears it. An
    /// amount asked of an order that cannot hold one, below zero or above the total, is refused; the caller discards the
    /// order then. A remainder the order already held, above a total that was lowered since, is not an amount anyone asked
    /// for: it is brought down to the total (the whole of it left for the door), never refused about a box the form may
    /// not even show.
    /// </summary>
    private Result SettleRemainingCollection(decimal? asked)
    {
        if (Channel != OrderChannel.WhatsApp || PaymentMethod != OrderPaymentMethod.BankTransfer)
        {
            RemainingCollection = null;
            return asked is null ? Result.Success() : Result.Failure(OrderTrackingErrors.RemainingOnlyForTransfer);
        }

        var amount = asked ?? Math.Min(RemainingCollection ?? 0m, Total);
        if (amount < 0)
            return Result.Failure(OrderTrackingErrors.RemainingBelowZero);
        if (amount > Total)
            return Result.Failure(OrderTrackingErrors.RemainingAboveTotal);

        RemainingCollection = amount;
        return Result.Success();
    }

    /// <summary>
    /// Moves the named pieces of this order to a stage, or clears it — the list's "tick and set" — as one step naming
    /// them; a piece already there, or not of this order, is left as it is — a piece holding a deleted stage's name is
    /// not at "none" (<see cref="TrackedOrderLine.IsAtStage"/>), so clearing it is a step. A stage is the tenant's to
    /// set right on any order but a cancelled one, like everything else the tenant decides: a parcel that has left —
    /// shipped, delivered, returned — may still hold the stage its pieces were last given, and the tenant moves it to
    /// where they ended.
    /// </summary>
    public Result SetLinesStage(IReadOnlyCollection<int> lineIds, int? stageId, string? stageName, DateTimeOffset now)
    {
        if (Status == TrackedOrderStatus.Cancelled)
            return Result.Failure(OrderTrackingErrors.Cancelled);

        var moving = Lines.Where(l => lineIds.Contains(l.Id) && !l.IsAtStage(stageId)).ToList();
        if (moving.Count == 0)
            return Result.Success();

        foreach (var line in moving)
            line.SetStage(stageId, now);
        Record(
            TrackedOrderEventKind.StageChanged,
            $"{string.Join(", ", moving.Select(l => l.ProductName))} → {stageName ?? "-"}",
            now
        );
        return Result.Success();
    }

    /// <summary>The tenant called the customer.</summary>
    public Result RecordCall(string? note, CallBackChoice then, DateOnly? day, DateTimeOffset now)
    {
        if (then == CallBackChoice.Set && day is null)
            return Result.Failure(OrderTrackingErrors.CallBackDayMissing);
        // "Aynı kalsın" with nothing said changes nothing: a call is worth a row only when it says something or moves
        // the call-back.
        if (then == CallBackChoice.Keep && string.IsNullOrWhiteSpace(note))
            return Result.Failure(OrderTrackingErrors.CallEmpty);

        Calls.Add(TrackedOrderCall.Create(now, note));
        Record(TrackedOrderEventKind.Called, note, now);

        switch (then)
        {
            case CallBackChoice.Set:
                // A call moves the day; the plan's own note is not what was said on the call, so it stays.
                SetCallBack(day!.Value, CallBackNote, now);
                break;
            case CallBackChoice.Done:
                // The call is what closes it: no step of its own, the call's is enough.
                CallBackOn = null;
                CallBackNote = null;
                break;
            // Keep: the day stays. With none to keep, nothing changes either.
        }
        return Result.Success();
    }

    /// <summary>
    /// The tenant sets the day to call the customer again, or moves it — one day at a time, in place — with a line on
    /// why, if it has one (the old line goes: the note is written for the day it sits beside). The same day and the same
    /// note again change nothing and record nothing. A day gone by is the caller's to refuse: the domain has no tenant day
    /// to read it on.
    /// </summary>
    public void SetCallBack(DateOnly day, string? note, DateTimeOffset now)
    {
        var clean = OrderText.Clean(note, CallBackNoteMaxLength);
        if (CallBackOn == day && CallBackNote == clean)
            return;

        CallBackOn = day;
        CallBackNote = clean;
        var when = day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        Record(TrackedOrderEventKind.CallBackSet, clean is null ? when : $"{when} {clean}", now);
    }

    /// <summary>
    /// A call logged by mistake is taken out — never edited: delete it and log it again. The row goes, and so does the
    /// step that repeated its note, so what was written is gone from the order; a step that says who took a call out, and
    /// when, takes their place. The call-back day is the order's own and is not touched. Whether this caller may is the
    /// handler's to say: the domain knows no users.
    /// </summary>
    public Result DeleteCall(TrackedOrderCall call, DateTimeOffset now)
    {
        if (!Calls.Remove(call))
            return Result.Failure(OrderTrackingErrors.CallNotFound);

        // The step a call wrote is the one of its own instant: RecordCall stamps both with the same `now`.
        var step = Events.FirstOrDefault(e => e.Kind == TrackedOrderEventKind.Called && e.At == call.CalledAt);
        if (step is not null)
            Events.Remove(step);

        Record(TrackedOrderEventKind.CallDeleted, detail: null, now);
        return Result.Success();
    }

    /// <summary>
    /// The tenant gives up the call-back a call planned: the order leaves "Aranacaklar", and the step says so. The
    /// calls stay as they were said — a log, not a plan. With no call-back to give up it changes nothing and records
    /// nothing.
    /// </summary>
    public void CancelCallBack(DateTimeOffset now)
    {
        if (CallBackOn is null)
            return;

        CallBackOn = null;
        CallBackNote = null;
        Record(TrackedOrderEventKind.CallBackCancelled, detail: null, now);
    }

    /// <summary>
    /// The parcel as the carrier reports it, typed in the panel — "Kargo bilgisi". A web order so changed is marked
    /// (<see cref="MarkByHand"/>), and ikas then fills only the parcel fields left empty.
    /// </summary>
    /// <remarks>
    /// The status follows the parcel's days, but never below one the order holds beyond them — ikas's "Delivered" or
    /// "Returned" with no day behind it: the dialog has days and no status box, so a carrier set right must not undo
    /// what ikas said. A parcel of DHL's export is not typed over (<see cref="DropDhlParcel"/> takes it off).
    /// </remarks>
    public Result RecordShipment(OrderShipment shipment, DateTimeOffset now)
    {
        if (HoldsDhlParcel)
            return Result.Failure(OrderTrackingErrors.DhlParcelLocked);
        if (Status == TrackedOrderStatus.Cancelled)
            return Result.Failure(OrderTrackingErrors.Cancelled);

        // A parcel saved as it is changes nothing — not even the status.
        var before = Parcel();
        var floor = Rank(Status) > Rank(StatusOf(before)) ? Status : TrackedOrderStatus.Open;
        SetShipment(shipment);
        if (Parcel() == before)
            return Result.Success();

        // The parcel as stored, not as typed: a tracking number of spaces is none, and ships nothing.
        Status = Further(StatusOf(Parcel()), floor);
        Record(TrackedOrderEventKind.ShipmentUpdated, Status.ToString(), now);
        RefreshSearchKey();
        MarkByHand(now);
        return Result.Success();
    }

    /// <summary>
    /// The parcel DHL's export tied to this order, as its latest row has it: the parcel fields become DHL's — its
    /// number, its days, no link — beside DHL's step and sentence, and the order stands where the parcel's days say. A
    /// cancelled order stays cancelled, the parcel written all the same (<see cref="InDhlConflict"/>). Each change of
    /// DHL's step, of its sentence or of the order's status is a step of the order's history; the same row again changes
    /// nothing. Never a hand edit: a web order is not marked.
    /// </summary>
    /// <remarks>
    /// An order holds one DHL parcel: another is refused, the same one is updated. A parcel without a tracking number is
    /// none, and is refused.
    /// </remarks>
    public Result TakeDhlParcel(int parcelId, DhlParcelState state, DateTimeOffset now)
    {
        if (DhlParcelId is { } held && held != parcelId)
            return Result.Failure(OrderTrackingErrors.DhlOrderHasParcel);
        if (OrderText.Clean(state.TrackingNumber, TrackingNumberMaxLength) is null)
            return Result.Failure(OrderTrackingErrors.DhlParcelIncomplete);

        var stepBefore = CarrierStep;
        var sentenceBefore = CarrierStatusText;
        var statusBefore = Status;
        DhlParcelId = parcelId;
        // DHL's step and the order's days never disagree: a delivered or returned step always has its day. Every
        // delivered row DHL's export carried had TESLIM TARIHI (and every returned one IADE TESLIM TARIHI, which is what
        // makes it returned); should one come without, the day is the moment the panel learned it — kept from then on.
        var deliveredAt =
            state.DeliveredAt ?? (state.Step == Domain.OrderTracking.CarrierStep.Delivered ? DeliveredAt ?? now : null);
        var returnedAt =
            state.ReturnedAt ?? (state.Step == Domain.OrderTracking.CarrierStep.Returned ? ReturnedAt ?? now : null);
        SetShipment(
            new OrderShipment(DhlCarrier, state.TrackingNumber, null, state.ShippedAt, deliveredAt, returnedAt)
        );
        CarrierStep = state.Step;
        CarrierStatusText = OrderText.Clean(state.StatusText, CarrierStatusTextMaxLength);
        if (CarrierStep != stepBefore || CarrierStatusText != sentenceBefore)
            CarrierStatusAt = now;
        if (Status != TrackedOrderStatus.Cancelled)
            Status = StatusOf(Parcel());
        if (CarrierStep != stepBefore || CarrierStatusText != sentenceBefore || Status != statusBefore)
            Record(TrackedOrderEventKind.DhlParcelTaken, $"{CarrierStep}|{CarrierStatusText}", now);
        RefreshSearchKey();
        return Result.Success();
    }

    /// <summary>
    /// "Eşleşmeyi kaldır": DHL's parcel leaves the order, with every parcel field, and the order goes back to where it
    /// stood before it — a WhatsApp order open, a web order at the web shop's own status. A web order's number and link
    /// go with the parcel; ikas writes them again only when it next changes that order. A cancelled order stays cancelled.
    /// </summary>
    public Result DropDhlParcel(DateTimeOffset now)
    {
        if (!HoldsDhlParcel)
            return Result.Failure(OrderTrackingErrors.DhlNoParcel);

        DhlParcelId = null;
        CarrierStep = null;
        CarrierStatusText = null;
        CarrierStatusAt = null;
        SetShipment(new OrderShipment(null, null, null, null, null));
        if (Status != TrackedOrderStatus.Cancelled)
        {
            if (Channel == OrderChannel.WhatsApp)
                Status = TrackedOrderStatus.Open;
            // ikas cancelled the order while DHL had it returned (the sync keeps a return): without the parcel, ikas's
            // cancel is what stands, as the sync's next turn would set it. Cancelled now: the moment ikas cancelled it
            // was never stored on this path — the return kept the order, and only ikas's status was written.
            else if (ChannelStatus == TrackedOrderStatus.Cancelled)
                CancelByChannel(now);
            else
                Status = ChannelStatus ?? TrackedOrderStatus.Open;
        }
        Record(TrackedOrderEventKind.DhlParcelDropped, detail: null, now);
        RefreshSearchKey();
        return Result.Success();
    }

    /// <summary>The parcel as stored, to tell whether a report changed any of it, and what its days say.</summary>
    private OrderShipment Parcel() => new(Carrier, TrackingNumber, TrackingLink, ShippedAt, DeliveredAt, ReturnedAt);

    /// <summary>
    /// Where an order stands, from what the carrier reports of its parcel — a typed order's, and a marked web order's
    /// beside the web shop's own status (<see cref="TakeOverMark"/>).
    /// </summary>
    private static TrackedOrderStatus StatusOf(OrderShipment shipment)
    {
        if (shipment.ReturnedAt is not null)
            return TrackedOrderStatus.Returned;
        if (shipment.DeliveredAt is not null)
            return TrackedOrderStatus.Delivered;
        return shipment.ShippedAt is not null || shipment.TrackingNumber is not null
            ? TrackedOrderStatus.Shipped
            : TrackedOrderStatus.Open;
    }

    /// <summary>
    /// Cancels an order of either channel. A web order needs no mark for it: the sync never reopens a cancelled order —
    /// it is still to be cancelled in ikas (<see cref="ChannelStatus"/>), and the tenant reopens it here with
    /// <see cref="Reopen"/>. A cancel says why: the reason is held by its id and its words are repeated on the order's
    /// step, as they were that day. That it is one still in use is the handler's to ask — the list is not this order's.
    /// </summary>
    public Result Cancel(DateTimeOffset now, OrderCancelReason reason, string? note = null)
    {
        if (Status == TrackedOrderStatus.Cancelled)
            return Result.Failure(OrderTrackingErrors.Cancelled);

        Status = TrackedOrderStatus.Cancelled;
        CancelledAt = now;
        CancelReasonId = reason.Id;
        CancelSystemReason = null;
        CancelNote = OrderText.Clean(note, CancelNoteMaxLength);
        Record(TrackedOrderEventKind.Cancelled, reason.Name, now);
        return Result.Success();
    }

    /// <summary>
    /// What a "Güncellendi" mark leaves to the web shop: its facts the tenant never edits (its order number, the customer's
    /// order count), each parcel field the panel holds empty — the tracking link only for the parcel the panel holds,
    /// the same tracking number or none — and ikas's cancel, the customer's, never a value the tenant typed. Otherwise the
    /// status goes the further of the parcel's and the web shop's own (<see cref="Further"/>): a web order's return
    /// reaches the panel as a status, never as a day. A cancelled order stays cancelled, and a returned one is not
    /// cancelled by ikas's cancel (the way ikas closes an unpaid order it never shipped). An order holding DHL's parcel
    /// takes none of ikas's parcel and no status from it — only the cancel.
    /// </summary>
    private void TakeOverMark(ChannelOrder source, DateTimeOffset now)
    {
        ExternalOrderNumber = OrderText.Clean(source.ExternalOrderNumber, ExternalIdMaxLength);
        CustomerOrderCount = source.CustomerOrderCount;

        if (!HoldsDhlParcel)
        {
            var reported = source.Shipment;
            // ikas's link tracks ikas's parcel: under another number the tenant typed it would open someone else's.
            var sameParcel =
                TrackingNumber is null
                || TrackingNumber == OrderText.Clean(reported.TrackingNumber, TrackingNumberMaxLength);
            var parcel = new OrderShipment(
                Carrier ?? reported.Carrier,
                TrackingNumber ?? reported.TrackingNumber,
                TrackingLink ?? (sameParcel ? reported.TrackingLink : null),
                ShippedAt ?? reported.ShippedAt,
                DeliveredAt ?? reported.DeliveredAt,
                ReturnedAt ?? reported.ReturnedAt
            );
            SetShipment(parcel);
        }
        ChannelStatus = source.Status;
        ChannelChangedAt = source.ChangedAt;

        if (Status == TrackedOrderStatus.Cancelled)
            return;
        if (source.Status == TrackedOrderStatus.Cancelled)
        {
            // ikas closes an unpaid order it never shipped by cancelling it: on an order the panel holds returned that is
            // only ikas catching up, and the return — its day, its place in the customer's returns — stands.
            if (Status == TrackedOrderStatus.Returned)
                return;
            CancelByChannel(source.CancelledAt ?? now);
            return;
        }
        // DHL's parcel says where the order stands.
        if (HoldsDhlParcel)
            return;
        // The parcel as stored: a tracking number of spaces ikas sends is none, and ships nothing.
        Status = Further(StatusOf(Parcel()), source.Status);
    }

    /// <summary>The order cancelled the way ikas cancels it: no reason anyone picked, the system's own.</summary>
    private void CancelByChannel(DateTimeOffset at)
    {
        Status = TrackedOrderStatus.Cancelled;
        CancelledAt = at;
        CancelReasonId = null;
        CancelSystemReason = SystemCancelReason.ChannelCancelled;
    }

    /// <summary>The one of two statuses a parcel has gone further to (<see cref="Rank"/>); the first on a tie.</summary>
    private static TrackedOrderStatus Further(TrackedOrderStatus status, TrackedOrderStatus other) =>
        Rank(other) > Rank(status) ? other : status;

    /// <summary>How far a parcel has gone. A cancel is no step on that road: it is decided before a rank is asked.</summary>
    private static int Rank(TrackedOrderStatus status) =>
        status switch
        {
            TrackedOrderStatus.Shipped => 1,
            TrackedOrderStatus.Delivered => 2,
            TrackedOrderStatus.Returned => 3,
            _ => 0,
        };

    /// <summary>
    /// All the web shop owns, as it has it now — an unmarked web order's, and a new one's. An order holding DHL's parcel
    /// keeps it, and the status it gives, unless ikas cancels the order — a cancel is not parcel data — and the parcel
    /// has not come back: on a returned one ikas's cancel is ikas catching up, as on a marked order
    /// (<see cref="TakeOverMark"/>).
    /// </summary>
    private void TakeChannel(ChannelOrder source, DateTimeOffset now)
    {
        ExternalOrderNumber = OrderText.Clean(source.ExternalOrderNumber, ExternalIdMaxLength);
        OrderedAt = source.OrderedAt;
        CustomerOrderCount = source.CustomerOrderCount;
        SetCustomer(source.Customer);
        PaymentMethod = source.PaymentMethod;
        ShippingFee = source.ShippingFee;
        Total = source.Total;
        GiftNote = OrderText.Clean(source.GiftNote, NoteMaxLength);
        CustomerNote = OrderText.Clean(source.CustomerNote, NoteMaxLength);
        if (!HoldsDhlParcel)
        {
            SetShipment(source.Shipment);
            Status = source.Status;
            CancelledAt = source.CancelledAt;
            CancelReasonId = null;
            CancelSystemReason =
                source.Status == TrackedOrderStatus.Cancelled
                    ? SystemCancelReason.ChannelCancelled
                    : null;
        }
        else if (source.Status == TrackedOrderStatus.Cancelled && Status != TrackedOrderStatus.Returned)
        {
            CancelByChannel(source.CancelledAt ?? now);
        }
        ChannelStatus = source.Status;
        ChannelChangedAt = source.ChangedAt;

        // Lines are matched by the web shop's line id, so a line keeps the stage and the punta mark the tenant gave it.
        var existing = Lines.Where(l => l.ExternalLineId is not null).ToDictionary(l => l.ExternalLineId!);
        var seen = new HashSet<string>();
        foreach (var draft in source.Lines)
        {
            var key = draft.ExternalLineId ?? string.Empty;
            seen.Add(key);
            if (existing.TryGetValue(key, out var line))
                line.Apply(draft with { FontByImage = line.FontByImage });
            else
                Lines.Add(TrackedOrderLine.From(draft));
        }

        foreach (var gone in Lines.Where(l => l.ExternalLineId is null || !seen.Contains(l.ExternalLineId)).ToList())
            Lines.Remove(gone);
    }

    /// <summary>
    /// Everything an order holds that someone can change, by what it is about, each part as one comparable value. The
    /// names are what a step of the order's history says changed — the screen words them
    /// (<c>orderTracking.event.part.*</c>) — and an edit that changes none of them leaves no step.
    /// </summary>
    private (string Part, string Value)[] Parts() => [.. ChannelParts(), .. TermsParts()];

    /// <summary>The names of the parts that differ from <paramref name="before"/>, in the order of <see cref="Parts"/>.</summary>
    private List<string> ChangedSince((string Part, string Value)[] before) =>
        [.. Parts().Where((part, i) => part.Value != before[i].Value).Select(part => part.Part)];

    /// <summary>
    /// A tenant's edit, as one step naming what it touched; none when it touched nothing. Says whether it touched anything.
    /// </summary>
    private bool RecordEdit((string Part, string Value)[] before, DateTimeOffset now)
    {
        var changed = ChangedSince(before);
        if (changed.Count == 0)
            return false;
        Record(TrackedOrderEventKind.Edited, string.Join(',', changed), now);
        return true;
    }

    /// <summary>
    /// What the tenant decides about an order, and whether its money came — the same on a web order and a typed one:
    /// the sync writes none of it.
    /// </summary>
    private (string Part, string Value)[] TermsParts() =>
        [
            ("PaymentStatus", PaymentStatus?.ToString() ?? string.Empty),
            (
                "ShipAfter",
                SpecialShipDate?.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture)
                    ?? string.Empty
            ),
            ("Urgent", IsUrgent ? "1" : "0"),
            ("Note", Note ?? string.Empty),
            ("PaymentNote", PaymentNoteId?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? string.Empty),
            // Nothing left and none are the same here: an order made a transfer starts at 0, which is no step of its own —
            // the method's change says it.
            (
                "Remaining",
                RemainingCollection is > 0
                    ? RemainingCollection.Value.ToString("F2", System.Globalization.CultureInfo.InvariantCulture)
                    : string.Empty
            ),
        ];

    /// <summary>Everything the web shop owns, by what it is about — see <see cref="Parts"/>.</summary>
    private (string Part, string Value)[] ChannelParts()
    {
        var invariant = System.Globalization.CultureInfo.InvariantCulture;
        static string Join(params string?[] values) => string.Join('\u001f', values);

        // The database keeps money to the kuruş ("1859.00"), the web shop's answer says "1859": the same amount, and no
        // change. Written the way the database holds it, so a read that brought nothing new writes nothing.
        string Money(decimal amount) =>
            decimal.Round(amount, 2, MidpointRounding.AwayFromZero).ToString("F2", invariant);

        return
        [
            ("Order", Join(ExternalOrderNumber, OrderedAt.ToUnixTimeSeconds().ToString(invariant))),
            ("Count", CustomerOrderCount.ToString(invariant)),
            ("Customer", Join(CustomerName, Phone)),
            ("Address", Join(City, District, AddressLine)),
            ("Payment", PaymentMethod?.ToString() ?? string.Empty),
            ("Amount", Join(Money(ShippingFee), Money(Total))),
            ("Notes", Join(GiftNote, CustomerNote)),
            (
                "Parcel",
                Join(
                    Carrier,
                    TrackingNumber,
                    TrackingLink,
                    ShippedAt?.ToUnixTimeSeconds().ToString(invariant),
                    DeliveredAt?.ToUnixTimeSeconds().ToString(invariant),
                    ReturnedAt?.ToUnixTimeSeconds().ToString(invariant),
                    Status.ToString(),
                    CancelledAt?.ToUnixTimeSeconds().ToString(invariant)
                )
            ),
            (
                "Pieces",
                string.Join(
                    '\u001d',
                    Lines
                        .OrderBy(l => l.ExternalLineId, StringComparer.Ordinal)
                        .Select(l =>
                            string.Join(
                                '\u001e',
                                l.ExternalLineId,
                                l.ProductName,
                                l.ImageId,
                                l.Quantity,
                                Money(l.UnitPrice),
                                l.Personalization,
                                // Sorted, not by place: the same choices sent in another order are no change.
                                string.Join(
                                    ',',
                                    l.Choices.OrderBy(c => c.Field)
                                        .ThenBy(c => c.Option, StringComparer.Ordinal)
                                        .ThenBy(c => c.Value, StringComparer.Ordinal)
                                        .Select(c => $"{(int)c.Field}:{c.Option}={c.Value}")
                                )
                            )
                        )
                )
            ),
        ];
    }

    /// <summary>Who the order goes to and where, as it holds them.</summary>
    public OrderCustomer Recipient() => new(CustomerName, Phone, City, District, AddressLine);

    private void SetCustomer(OrderCustomer customer)
    {
        CustomerName = OrderText.Clean(customer.Name, NameMaxLength) ?? string.Empty;
        Phone = OrderText.Clean(customer.Phone, PhoneMaxLength) ?? string.Empty;
        City = OrderText.Clean(customer.City, PlaceMaxLength) ?? string.Empty;
        District = OrderText.Clean(customer.District, PlaceMaxLength) ?? string.Empty;
        AddressLine = OrderText.Clean(customer.AddressLine, AddressMaxLength) ?? string.Empty;
        CustomerKey = KeyOf(CustomerName, Phone);
    }

    private void SetTerms(OrderTerms terms)
    {
        SpecialShipDate = terms.SpecialShipDate;
        IsUrgent = terms.IsUrgent;
        Note = OrderText.Clean(terms.Note, NoteMaxLength);
        PaymentNoteId = terms.PaymentNoteId;
    }

    private void SetPayment(OrderPaymentMethod? paymentMethod, decimal shippingFee, string? giftNote)
    {
        PaymentMethod = paymentMethod;
        ShippingFee = shippingFee;
        GiftNote = OrderText.Clean(giftNote, NoteMaxLength);
    }

    private void SetShipment(OrderShipment shipment)
    {
        Carrier = OrderText.Clean(shipment.Carrier, CarrierMaxLength);
        TrackingNumber = OrderText.Clean(shipment.TrackingNumber, TrackingNumberMaxLength);
        TrackingLink = OrderText.Clean(shipment.TrackingLink, TrackingLinkMaxLength);
        ShippedAt = shipment.ShippedAt;
        DeliveredAt = shipment.DeliveredAt;
        ReturnedAt = shipment.ReturnedAt;
    }

    private void Record(TrackedOrderEventKind kind, string? detail, DateTimeOffset now)
    {
        Events.Add(TrackedOrderEvent.Create(kind, detail, now));
        LastActivityAt = now;
    }

    private void RefreshSearchKey()
    {
        CustomerSearchKey = NameSearchKeyOf(CustomerName);
        PhoneSearchKey = PhoneSearchKeyOf(Phone);
        NumberSearchKey = OrderText.Fit(
            OrderSearchText.KeyOf([
                Number.ToString(System.Globalization.CultureInfo.InvariantCulture),
                ExternalOrderNumber,
                TrackingNumber,
            ]),
            NumberSearchKeyMaxLength
        );
    }

    /// <summary>
    /// A Turkish number as it is dialled at home, "05321112233", beside the stored "+905321112233" — so a phone typed
    /// either way into the search finds the order.
    /// </summary>
    private static string? NationalPhone(string phone) =>
        phone.StartsWith("+90", StringComparison.Ordinal) && phone.Length > 3 ? "0" + phone[3..] : null;

    /// <summary>What a search finds a customer's name by — an order's and a customer record's alike.</summary>
    internal static string NameSearchKeyOf(string name) =>
        OrderText.Fit(OrderSearchText.Compact(name), CustomerSearchKeyMaxLength);

    /// <summary>What a search finds a phone by, typed either way — an order's and a customer record's alike.</summary>
    internal static string PhoneSearchKeyOf(string phone) =>
        OrderText.Fit(OrderSearchText.KeyOf([phone, NationalPhone(phone)]), PhoneSearchKeyMaxLength);
}
