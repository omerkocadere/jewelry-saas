namespace KuyumSmart.Domain.OrderTracking;

/// <summary>Who the parcel goes to.</summary>
public sealed record OrderCustomer(string Name, string Phone, string City, string District, string AddressLine);

/// <summary>
/// What the shop decides about an order, whichever channel it came from — never its kind, which is how the order came to
/// be and stays.
/// </summary>
/// <param name="SpecialShipDate">Not to be shipped before this day — the customer asked.</param>
/// <param name="PaymentNote">"Görselden sonra havale bekleniyor" — how the payment may still change.</param>
public sealed record OrderTerms(DateOnly? SpecialShipDate, bool IsUrgent, string? Note, string? PaymentNote);

/// <summary>The parcel as the carrier knows it.</summary>
/// <param name="ReturnedAt">The day the parcel came back to the shop — a typed order's; a web order's return is the web shop's status.</param>
public sealed record OrderShipment(
    string? Carrier,
    string? TrackingNumber,
    string? TrackingLink,
    DateTimeOffset? ShippedAt,
    DateTimeOffset? DeliveredAt,
    DateTimeOffset? ReturnedAt = null
);

/// <summary>An order as the web shop has it now — everything the shop does not decide itself.</summary>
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
/// One order on the shop's tracking panel — taken from a WhatsApp chat, or read from the web shop.
/// </summary>
/// <remarks>
/// <para><b>Two owners, never crossing.</b> A web order's customer, address, lines, prices, cancellation and parcel belong
/// to the web shop: the sync rewrites them (<see cref="ApplyChannel"/>) and the panel cannot edit them. What the shop
/// decides — a ship-after date, urgency, its note, the payment note, each line's production stage and
/// "görsele göre punta" — belongs to the panel, and the sync never touches it. An order typed in the panel belongs to
/// the panel whole.</para>
/// <para><b>Nothing is written back to the web shop.</b> The panel reads it; WhatsApp orders live only here.</para>
/// <para><b>The search keys are kept current by every change</b> (<see cref="OrderSearchText"/>), one per place the
/// shop looks an order up by — the customer, the phone, the numbers — and each line's, what is written on the piece, so
/// the search can be narrowed to one of them. A product's name is in none: "Altın Kaplama" is on nearly every piece, and
/// the kind, group and product filters find a product.</para>
/// <para>Not deletable: a mistaken order is cancelled, and its timeline says who did it.</para>
/// </remarks>
public sealed class TrackedOrder : BaseAuditableEntity<int>, ITenantEntity
{
    public const int NameMaxLength = 200;
    public const int PhoneMaxLength = 30;
    public const int PlaceMaxLength = 100;
    public const int AddressMaxLength = 1000;
    public const int NoteMaxLength = 1000;
    public const int ExternalIdMaxLength = 64;
    public const int CarrierMaxLength = 100;
    public const int TrackingNumberMaxLength = 100;
    public const int TrackingLinkMaxLength = 500;
    public const int CustomerSearchKeyMaxLength = NameMaxLength;
    public const int CustomerKeyMaxLength = PhoneMaxLength + 1 + CustomerSearchKeyMaxLength;

    /// <summary>The customer's key: the phone as stored, then the name folded — case, marks and spacing ignored.</summary>
    public static string KeyOf(string name, string phone) =>
        OrderText.Fit($"{phone.Trim()}|{OrderSearchText.Compact(name)}", CustomerKeyMaxLength);

    public const int PhoneSearchKeyMaxLength = 2 * PhoneMaxLength + 1;
    public const int NumberSearchKeyMaxLength = 2 * ExternalIdMaxLength + TrackingNumberMaxLength;

    public int TenantId { get; set; }

    /// <summary>The shop's own order number, counting from 1 across both channels.</summary>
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

    /// <summary>How many orders the customer has placed with the shop, this one included.</summary>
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

    public string? PaymentNote { get; private set; }

    /// <summary>Whether a WhatsApp order's money is in. Null on a web order, and on one nobody said it of.</summary>
    public OrderPaymentStatus? PaymentStatus { get; private set; }

    public decimal ShippingFee { get; private set; }

    public decimal Total { get; private set; }

    public string? GiftNote { get; private set; }

    /// <summary>The customer's own note on a web order.</summary>
    public string? CustomerNote { get; private set; }

    /// <summary>The shop's note: "kargo öncesi görsel atılacak".</summary>
    public string? Note { get; private set; }

    public DateOnly? SpecialShipDate { get; private set; }

    public bool IsUrgent { get; private set; }

    public string? Carrier { get; private set; }

    public string? TrackingNumber { get; private set; }

    public string? TrackingLink { get; private set; }

    public DateTimeOffset? ShippedAt { get; private set; }

    public DateTimeOffset? DeliveredAt { get; private set; }

    /// <summary>
    /// The day the latest call said to call the customer again — "Aranacaklar" lists it from that day on. A later call
    /// without one ends it.
    /// </summary>
    public DateOnly? CallBackOn { get; private set; }

    /// <summary>The day a typed order's parcel came back. A web order's return is read from the web shop's status.</summary>
    public DateTimeOffset? ReturnedAt { get; private set; }

    public DateTimeOffset? CancelledAt { get; private set; }

    /// <summary>When the web shop last changed the order, as of the version taken. Null for one typed in the panel.</summary>
    public DateTimeOffset? ChannelChangedAt { get; private set; }

    /// <summary>The customer's name, folded for the search.</summary>
    public string CustomerSearchKey { get; private set; } = string.Empty;

    /// <summary>The phone as stored and as dialled at home: "905321112233|05321112233".</summary>
    public string PhoneSearchKey { get; private set; } = string.Empty;

    /// <summary>The shop's order number, the web shop's, and the parcel's tracking number.</summary>
    public string NumberSearchKey { get; private set; } = string.Empty;

    public ICollection<TrackedOrderLine> Lines { get; private set; } = [];

    public ICollection<TrackedOrderCall> Calls { get; private set; } = [];

    public ICollection<TrackedOrderEvent> Events { get; private set; } = [];

    /// <summary>Typed in the panel — the panel owns all of it.</summary>
    public bool IsManual => ExternalOrderId is null;

    private TrackedOrder() { }

    /// <summary>
    /// An order taken from a chat, typed in the panel — always a WhatsApp order: a web order comes only by the sync. A new
    /// sale, or — "Tamir / bakım gönder" — a repair of a delivered order, linked to it.
    /// </summary>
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
        TrackedOrder? repairOf = null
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
        return order.WithLines(lines, now);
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
    /// order is the web shop's — the next sync would bring it back.
    /// </summary>
    public Result CanDelete()
    {
        if (!IsManual)
            return Result.Failure(OrderTrackingErrors.ChannelOwned);
        return Status == TrackedOrderStatus.Cancelled
            ? Result.Success()
            : Result.Failure(OrderTrackingErrors.NotCancelled);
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
        order.SetCustomer(
            new OrderCustomer(source.CustomerName, source.Phone, source.City, source.District, source.AddressLine)
        );
        order.SetPayment(OrderPaymentMethod.BankTransfer, source.ShippingFee, source.GiftNote);
        order.PaymentStatus = OrderPaymentStatus.Awaiting;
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
        order.TakeChannel(source);
        order.Record(TrackedOrderEventKind.Created, detail: null, now);
        order.RefreshSearchKey();
        return order;
    }

    /// <summary>
    /// The web shop's current version of the order. Rewrites what the web shop owns, keeps what the shop decided, and
    /// says whether anything changed. The step it records names what the change was about (<see cref="ChannelParts"/>),
    /// never the old values: a customer's previous phone or address is not kept in the order's history.
    /// </summary>
    /// <remarks>
    /// The same version read again records no step even when the pieces now read differently: the shop filed a variant
    /// type anew and the order was read again, but the web shop changed nothing, and its history says only what it did.
    /// </remarks>
    public bool ApplyChannel(ChannelOrder source, DateTimeOffset now)
    {
        var before = Parts();
        var statusBefore = Status;
        var sameVersion = source.ChangedAt is not null && source.ChangedAt == ChannelChangedAt;
        TakeChannel(source);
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
    /// The shop's corrections to an order it typed: who, what and how. Each line keeps its production stage when its
    /// <paramref name="lineIds"/> entry names it.
    /// </summary>
    /// <param name="lineIds">The existing line each draft replaces, in the drafts' order; null for a new line.</param>
    public Result EditManual(
        OrderCustomer customer,
        OrderTerms terms,
        OrderPaymentMethod? paymentMethod,
        decimal shippingFee,
        string? giftNote,
        IReadOnlyList<OrderLineDraft> lines,
        IReadOnlyList<int?> lineIds,
        DateTimeOffset now,
        OrderPaymentStatus? paymentStatus = null,
        DateTimeOffset? orderedAt = null
    )
    {
        if (!IsManual)
            return Result.Failure(OrderTrackingErrors.ChannelOwned);
        if (Status == TrackedOrderStatus.Cancelled)
            return Result.Failure(OrderTrackingErrors.Cancelled);

        var before = Parts();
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

        // "Güncellendi": a piece the shop says changed — once; the switch off on a later edit leaves the mark.
        for (var i = 0; i < lines.Count; i++)
        {
            if (lines[i].MarkUpdated && next[i].MarkUpdated(now))
                Record(TrackedOrderEventKind.PieceMarkedUpdated, next[i].ProductName, now);
        }

        SetCustomer(customer);
        SetTerms(terms);
        SetPayment(paymentMethod, shippingFee, giftNote);
        PaymentStatus = paymentStatus;
        Total = Lines.Sum(l => l.LineTotal) + ShippingFee;
        RecordEdit(before, now);
        RefreshSearchKey();
        return Result.Success();
    }

    /// <summary>
    /// What the shop decides about any order — a web order's only editable part — and a WhatsApp order's gift note with it.
    /// </summary>
    public Result EditTerms(OrderTerms terms, string? giftNote, DateTimeOffset now)
    {
        if (Status == TrackedOrderStatus.Cancelled)
            return Result.Failure(OrderTrackingErrors.Cancelled);
        // The gift note is the shop's on a WhatsApp order, edited with the other notes; on a web order it is what the
        // customer wrote in the web shop, which the next sync would write back.
        var gift = OrderText.Clean(giftNote, NoteMaxLength);
        if (gift != GiftNote && !IsManual)
            return Result.Failure(OrderTrackingErrors.ChannelOwned);

        var before = Parts();
        SetTerms(terms);
        GiftNote = gift;
        RecordEdit(before, now);
        RefreshSearchKey();
        return Result.Success();
    }

    /// <summary>Moves one line to a production stage, or clears it — the drawer's; the rule is <see cref="SetLinesStage"/>'s.</summary>
    public Result SetLineStage(int lineId, int? stageId, string? stageName, DateTimeOffset now) =>
        Lines.Any(l => l.Id == lineId)
            ? SetLinesStage([lineId], stageId, stageName, now)
            : Result.Failure(OrderTrackingErrors.LineNotFound);

    /// <summary>
    /// A WhatsApp order's payment, changed where it is read — "Havale bekleniyor", then "geldi" — as one step when it
    /// differs. A web order's payment is the web shop's.
    /// </summary>
    public Result ChangePayment(OrderPaymentMethod? method, OrderPaymentStatus? status, DateTimeOffset now)
    {
        if (!IsManual)
            return Result.Failure(OrderTrackingErrors.ChannelOwned);
        if (Status == TrackedOrderStatus.Cancelled)
            return Result.Failure(OrderTrackingErrors.Cancelled);

        var before = Parts();
        PaymentMethod = method;
        PaymentStatus = status;
        RecordEdit(before, now);
        return Result.Success();
    }

    /// <summary>
    /// Moves the named pieces of this order to a stage, or clears it — the list's "tick and set" — as one step naming
    /// them; a piece already there, or not of this order, is left as it is. Only an open order's pieces move: a parcel
    /// that has left — or a cancelled order — is past production.
    /// </summary>
    public Result SetLinesStage(IReadOnlyCollection<int> lineIds, int? stageId, string? stageName, DateTimeOffset now)
    {
        if (Status != TrackedOrderStatus.Open)
            return Result.Failure(OrderTrackingErrors.NotOpen);

        var moving = Lines.Where(l => lineIds.Contains(l.Id) && l.ProductionStageId != stageId).ToList();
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

    /// <summary>The shop called the customer.</summary>
    public void RecordCall(string? note, DateOnly? callBackOn, DateTimeOffset now)
    {
        Calls.Add(TrackedOrderCall.Create(now, note, callBackOn));
        CallBackOn = callBackOn;
        Record(TrackedOrderEventKind.Called, note, now);
    }

    /// <summary>The parcel as the carrier reports it — for an order the web shop does not ship through.</summary>
    public Result RecordShipment(OrderShipment shipment, DateTimeOffset now)
    {
        if (!IsManual)
            return Result.Failure(OrderTrackingErrors.ChannelOwned);
        if (Status == TrackedOrderStatus.Cancelled)
            return Result.Failure(OrderTrackingErrors.Cancelled);

        var before = Parts();
        SetShipment(shipment);
        Status = StatusOf(shipment);
        if (ChangedSince(before).Count == 0)
            return Result.Success();

        Record(TrackedOrderEventKind.ShipmentUpdated, Status.ToString(), now);
        RefreshSearchKey();
        return Result.Success();
    }

    /// <summary>Where a typed order stands, from what the carrier reports of its parcel.</summary>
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

    /// <summary>Cancels an order the shop typed. A web order is cancelled in the web shop, and the sync brings it here.</summary>
    public Result Cancel(DateTimeOffset now)
    {
        if (!IsManual)
            return Result.Failure(OrderTrackingErrors.ChannelOwned);
        if (Status == TrackedOrderStatus.Cancelled)
            return Result.Failure(OrderTrackingErrors.Cancelled);

        Status = TrackedOrderStatus.Cancelled;
        CancelledAt = now;
        Record(TrackedOrderEventKind.Cancelled, detail: null, now);
        return Result.Success();
    }

    private void TakeChannel(ChannelOrder source)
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
        SetShipment(source.Shipment);
        Status = source.Status;
        CancelledAt = source.CancelledAt;
        ChannelChangedAt = source.ChangedAt;

        // Lines are matched by the web shop's line id, so a line keeps the stage and the punta mark the shop gave it.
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

    /// <summary>A shop's edit, as one step naming what it touched; none when it touched nothing.</summary>
    private void RecordEdit((string Part, string Value)[] before, DateTimeOffset now)
    {
        var changed = ChangedSince(before);
        if (changed.Count > 0)
            Record(TrackedOrderEventKind.Edited, string.Join(',', changed), now);
    }

    /// <summary>What the shop decides about an order — the same on a web order and a typed one.</summary>
    private (string Part, string Value)[] TermsParts() =>
        [
            (
                "ShipAfter",
                SpecialShipDate?.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture)
                    ?? string.Empty
            ),
            ("Urgent", IsUrgent ? "1" : "0"),
            ("Note", Note ?? string.Empty),
            ("PaymentNote", PaymentNote ?? string.Empty),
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
            ("PaymentStatus", PaymentStatus?.ToString() ?? string.Empty),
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
                                l.Figure,
                                l.ChainType,
                                l.Size,
                                l.Plating,
                                l.StoneStyle,
                                l.DesignTemplate,
                                string.Join(',', l.ExtraOptions.Select(o => $"{o.Name}={o.Value}"))
                            )
                        )
                )
            ),
        ];
    }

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
        PaymentNote = OrderText.Clean(terms.PaymentNote, NoteMaxLength);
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

    private void Record(TrackedOrderEventKind kind, string? detail, DateTimeOffset now) =>
        Events.Add(TrackedOrderEvent.Create(kind, detail, now));

    private void RefreshSearchKey()
    {
        CustomerSearchKey = OrderText.Fit(OrderSearchText.Compact(CustomerName), CustomerSearchKeyMaxLength);
        PhoneSearchKey = OrderText.Fit(OrderSearchText.KeyOf([Phone, NationalPhone(Phone)]), PhoneSearchKeyMaxLength);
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
    internal static string? NationalPhone(string phone) =>
        phone.StartsWith("+90", StringComparison.Ordinal) && phone.Length > 3 ? "0" + phone[3..] : null;
}
