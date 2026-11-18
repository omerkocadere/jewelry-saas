namespace KuyumSmart.Domain.OrderTracking;

/// <summary>Where the order was taken: written into the panel from a WhatsApp chat, or placed on the web shop (ikas).</summary>
public enum OrderChannel
{
    WhatsApp = 1,
    Web = 2,
}

/// <summary>
/// How an order came to be — never picked by hand: a typed order is a new sale; a resend after a return and a repair
/// are made from the order they follow (<see cref="TrackedOrder.SourceOrderId"/>), each a new parcel of its own.
/// </summary>
public enum OrderKind
{
    NewSale = 1,

    /// <summary>A parcel that came back and is sent again — a cash-on-delivery the customer did not take, paid by transfer.</summary>
    ResendAfterReturn = 2,

    /// <summary>A delivered piece sent back to the customer repaired or serviced — usually free.</summary>
    Repair = 3,
}

/// <summary>Where the parcel is. Production is per line (<see cref="ProductionStage"/>), not here.</summary>
public enum TrackedOrderStatus
{
    /// <summary>Not handed to the carrier yet — in production, waiting, or ready.</summary>
    Open = 1,
    Shipped = 2,
    Delivered = 3,
    Cancelled = 4,

    /// <summary>Came back: refused at the door, undeliverable, or refunded.</summary>
    Returned = 5,
}

/// <summary>How the customer pays — the web shop's methods, which a WhatsApp order uses too.</summary>
public enum OrderPaymentMethod
{
    CashOnDelivery = 1,
    CardOnDelivery = 2,
    CreditCard = 3,
    BankTransfer = 4,
    Other = 5,
}

/// <summary>
/// Whether a WhatsApp order's money is in: "Havale bekleniyor" — the customer promised a transfer — then "geldi". A web
/// order's payment is the web shop's and has none here.
/// </summary>
public enum OrderPaymentStatus
{
    Awaiting = 1,
    Received = 2,
}

/// <summary>
/// Why a cancelled order was cancelled when nobody picked a reason from the tenant's list — the system's own two. Held
/// instead of <see cref="TrackedOrder.CancelReasonId"/>, never beside it.
/// </summary>
public enum SystemCancelReason
{
    /// <summary>ikas cancelled the order: no reason anyone picked, and a cancelled order holds none blank.</summary>
    ChannelCancelled = 1,

    /// <summary>An order cancelled before a reason was asked for — the migration wrote it, nobody picks it.</summary>
    Unrecorded = 2,
}

/// <summary>
/// Another name or phone typed on a WhatsApp order whose customer has other orders: the tenant says which it is.
/// </summary>
public enum CustomerChange
{
    /// <summary>"Müşterinin bilgisini düzelt": the same person, set right on every WhatsApp order of theirs.</summary>
    Correction = 1,

    /// <summary>"Bu sipariş başka bir müşterinin": this order alone moves to the customer typed.</summary>
    AnotherCustomer = 2,
}

/// <summary>Where the list's search box looks: everywhere, or only in one of the places an order is known by.</summary>
public enum OrderSearchScope
{
    /// <summary>What is written on the pieces, the customer and the numbers — the phone only when asked for.</summary>
    Everywhere = 0,

    /// <summary>What is written on a piece: "N K C", "Mücahit Deniz".</summary>
    Personalization = 1,

    /// <summary>The customer's name.</summary>
    Customer = 2,

    /// <summary>
    /// Never part of <see cref="Everywhere"/>: a phone's digits would answer every number typed — "6", "1037" — with
    /// orders that only share a digit.
    /// </summary>
    Phone = 3,

    /// <summary>The tenant's order number, the web shop's, and the parcel's tracking number.</summary>
    Number = 4,

    /// <summary>
    /// "Harflerle": a piece's letter charms in any order (<see cref="TrackedOrderLine.LetterKey"/>) — "mire" finds
    /// "İ+R+E+M+SONSUZ". Letters the term leaves out may be on the piece; a piece of exactly the term's letters comes
    /// first. Two letters at least.
    /// </summary>
    Letters = 5,
}

/// <summary>Which of an order's days the list's period reads.</summary>
public enum OrderDate
{
    /// <summary>The day the customer ordered — typed, or the web shop's.</summary>
    Ordered = 0,

    /// <summary>
    /// The day the order came into the panel: typed, or brought in by the sync. Apart from <see cref="Ordered"/> for an
    /// order typed late, and for one imported from the tenant's old sheet.
    /// </summary>
    Added = 1,

    /// <summary>The day of the order's latest timeline step (<see cref="TrackedOrder.LastActivityAt"/>).</summary>
    LastActivity = 2,

    /// <summary>
    /// The day the parcel went (<see cref="TrackedOrder.ShippedAt"/>): "3 gün önce kargoya verdiklerim". An order with no
    /// ship day is in no period.
    /// </summary>
    Shipped = 3,

    /// <summary>
    /// The day the customer asked the parcel not to go before (<see cref="TrackedOrder.SpecialShipDate"/>): "bu hafta
    /// özel tarihi olanlar". An order with no special day is in no period.
    /// </summary>
    SpecialShipDate = 4,
}

/// <summary>How a product is fulfilled: picked off the shelf, or drawn and made for this order.</summary>
public enum CatalogFulfilment
{
    Stock = 1,
    Drawing = 2,
}

/// <summary>
/// The colour a tenant gives a production stage's tag in the order list — one of the design system's hues, never a hex:
/// a fixed tone is legible in one theme and lost in the other, a hue is resolved by the theme when it is painted.
/// </summary>
/// <remarks>Named for the hue the tenant sees; the screen maps each to its theme colour (<c>stage-tag</c>).</remarks>
public enum StageColor
{
    /// <summary>What every stage wore before the colour could be chosen, and what a new one starts with.</summary>
    Orange = 1,
    Green = 2,
    Blue = 3,
    Red = 4,
    Grey = 5,
    Teal = 6,
    Indigo = 7,
    Pink = 8,
    Fuchsia = 9,
    Lime = 10,
    Cyan = 11,
}

/// <summary>
/// The column of an order line a web-shop variant type fills. One mapping per variant type name serves every product
/// that carries it — "Zincir Uzunluğu" is the chain length on all of them.
/// </summary>
public enum LineField
{
    Personalization = 1,
    Figure = 2,
    ChainType = 3,

    /// <summary>Chain length or ring size: the one measure a piece has.</summary>
    Size = 4,
    Plating = 5,

    /// <summary>Taşlı / taşsız / atlamalı taşlı.</summary>
    StoneStyle = 6,
    DesignTemplate = 7,

    /// <summary>Kept on the line as an extra option, in no column.</summary>
    Ignored = 8,
}

/// <summary>What happened to an order, for its timeline.</summary>
public enum TrackedOrderEventKind
{
    Created = 1,
    Edited = 2,
    StageChanged = 3,
    ShipmentUpdated = 4,
    Cancelled = 5,
    Called = 6,
    ChannelUpdated = 7,

    /// <summary>
    /// The tenant marked a piece "Güncellendi" — the detail names the piece. No longer written (the mark is the
    /// order's, <see cref="OrderMarkedUpdated"/>); kept because the history rows already written read it.
    /// </summary>
    PieceMarkedUpdated = 8,

    /// <summary>"Güncellendi" switched on for the order — by the tenant, or by its first edit of a web order.</summary>
    OrderMarkedUpdated = 9,

    /// <summary>"Güncellendi" switched off: the order is no longer marked.</summary>
    OrderUnmarkedUpdated = 10,

    /// <summary>"Bu mükerrer değil": the tenant said the order is no duplicate, and it is no longer offered as one.</summary>
    DuplicateDismissed = 11,

    /// <summary>"Mükerrer uyarısını geri getir": the dismissal taken back, the order offered as a duplicate again.</summary>
    DuplicateRestored = 12,

    /// <summary>"Tekrar aramayı kaldır": the tenant gave up the call-back; the calls already logged stay.</summary>
    CallBackCancelled = 13,

    /// <summary>
    /// The tenant set the call-back day, or changed it — the detail is the new day, as <c>yyyy-MM-dd</c>, and after a
    /// space the note written beside it, when there is one.
    /// </summary>
    CallBackSet = 14,

    /// <summary>"Siparişi geri aç": a cancel taken back — the order stands where its parcel, or the web shop, says.</summary>
    Reopened = 15,

    /// <summary>
    /// "Aramayı sil": a call logged by mistake was taken out — who and when, never what it said: the call's own step, which
    /// repeated its note, goes with it.
    /// </summary>
    CallDeleted = 16,

    /// <summary>
    /// DHL's export changed the order's parcel — its step, its sentence, or the status it gives the order — the first time
    /// it tied the parcel, and each change after. The detail is data, <c>{CarrierStep}|{sentence}</c>
    /// ("Undelivered|Teslim Edilemedi"), for the screen to word.
    /// </summary>
    DhlParcelTaken = 17,

    /// <summary>"Eşleşmeyi kaldır": DHL's parcel left the order, which went back to where it stood before it.</summary>
    DhlParcelDropped = 18,
}

/// <summary>What becomes of the order's call-back once the tenant has called the customer.</summary>
public enum CallBackChoice
{
    /// <summary>"Aradım, iş bitti": the call-back is closed.</summary>
    Done = 1,

    /// <summary>"Aynı kalsın": the day stays, the call is only logged.</summary>
    Keep = 2,

    /// <summary>"Tekrar ara" / "Başka güne al": the call-back is set to a day.</summary>
    Set = 3,
}
