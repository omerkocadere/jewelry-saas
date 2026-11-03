namespace KuyumSmart.Domain.OrderTracking;

/// <summary>
/// The tenant's order-tracking settings: how far back web orders are taken, where the sync has read to, and the ready-made
/// choices the order forms and the cancel offer.
/// </summary>
public sealed class OrderTrackingSettings : BaseAuditableEntity<int>, ITenantEntity
{
    public const int MerchantIdMaxLength = 64;

    /// <summary>How many ready-made choices one list holds — a handful is what a tap-to-pick list is for.</summary>
    public const int ChoicesMax = 30;

    /// <summary>One choice's length: a plating's name or a short note, never a paragraph.</summary>
    public const int ChoiceMaxLength = 200;

    /// <summary>How many days apart two orders of one customer can be and still be offered as a possible duplicate — what a new tenant starts with.</summary>
    public const int DefaultDuplicateWindowDays = 10;

    /// <summary>The shortest duplicate window the owner can set: a day.</summary>
    public const int DuplicateWindowMin = 1;

    /// <summary>The longest: two months — past it, an earlier order is a repeat purchase, not a double entry.</summary>
    public const int DuplicateWindowMax = 60;

    public int TenantId { get; set; }

    /// <summary>Web orders placed before this are not brought into the panel — the tenant's history stays in the web shop.</summary>
    public DateTimeOffset ImportFrom { get; private set; }

    /// <summary>The web shop's store id — part of every product picture's address.</summary>
    public string? MerchantId { get; private set; }

    /// <summary>Every web order changed before this has been read. Null until the first sync finishes.</summary>
    public DateTimeOffset? OrdersCheckedUntil { get; private set; }

    public DateTimeOffset? CatalogSyncedAt { get; private set; }

    /// <summary>
    /// The owner asked for the products to be read again, however recently they were. Kept here rather than handed to
    /// one job, so a "sync now" that finds a turn running is done by the next one.
    /// </summary>
    public bool CatalogAsked { get; private set; }

    /// <summary>
    /// How many times the owner has asked for every order again (<see cref="RereadOrders"/>). A turn moves
    /// <see cref="OrdersCheckedUntil"/> only when this has not changed while it read: the checkpoint alone cannot say,
    /// since a re-read asked during a turn that began with none writes null over null.
    /// </summary>
    public int RereadRequests { get; private set; }

    /// <summary>
    /// When ikas refused the tenant's connection — an app removed from the store, a secret no longer valid. The sync
    /// does not ask again until the owner connects the store again; null while it reads.
    /// </summary>
    public DateTimeOffset? ConnectionRefusedAt { get; private set; }

    /// <summary>
    /// The platings a typed piece is offered when its product sells none in the web shop — "14K altın 0,10 mikron". The
    /// box still takes any text: a list to pick from, not a rule.
    /// </summary>
    public List<string> PlatingChoices { get; private set; } = [];

    /// <summary>Payment notes the tenant writes again and again — "Görselden sonra havale bekleniyor".</summary>
    public List<string> PaymentNoteChoices { get; private set; } = [];

    /// <summary>Order notes the tenant writes again and again — "Kargo öncesi görsel atılacak".</summary>
    public List<string> OrderNoteChoices { get; private set; } = [];

    /// <summary>
    /// What a tenant that has set none starts with: a cancel needs a reason from the list, so the list is never empty.
    /// </summary>
    public static readonly IReadOnlyList<string> DefaultCancelReasons =
    [
        "Müşteri vazgeçti",
        "Ödeme gelmedi",
        "Stokta yok",
        "Mükerrer sipariş",
    ];

    /// <summary>
    /// The reasons a cancel is picked from — the list's rule, as the payment note's: one value, so the order list
    /// filters by it and the report counts it exactly. Never empty: <see cref="SetChoices"/> keeps the list it has when
    /// handed none, and the table refuses an empty one (<c>CK_OrderTrackingSettings_CancelReasons</c>).
    /// </summary>
    public List<string> CancelReasonChoices { get; private set; } = [.. DefaultCancelReasons];

    /// <summary>
    /// How many days apart two orders of one customer can be and still be offered as a possible duplicate, between
    /// <see cref="DuplicateWindowMin"/> and <see cref="DuplicateWindowMax"/>.
    /// </summary>
    public int DuplicateWindowDays { get; private set; } = DefaultDuplicateWindowDays;

    /// <summary>
    /// The owner has turned on reading DHL's shipment export (<see cref="SetDhlExport"/>): an upload is taken only while
    /// this is on. Off for every tenant until its owner says otherwise.
    /// </summary>
    public bool DhlExportOn { get; private set; }

    private OrderTrackingSettings() { }

    /// <summary>The owner turns reading DHL's shipment export on or off. Parcels already tied stay as they are.</summary>
    public void SetDhlExport(bool on) => DhlExportOn = on;

    /// <summary>
    /// The tenant's ready-made choices, each list as typed: trimmed, blanks and repeats dropped, in its order — and the
    /// duplicate window, kept as given (the command's validator holds it to its range).
    /// </summary>
    public void SetChoices(
        IEnumerable<string> plating,
        IEnumerable<string> paymentNotes,
        IEnumerable<string> orderNotes,
        IEnumerable<string> cancelReasons,
        int duplicateWindowDays
    )
    {
        PlatingChoices = Tidy(plating);
        PaymentNoteChoices = Tidy(paymentNotes);
        OrderNoteChoices = Tidy(orderNotes);
        // A tenant always has a reason to cancel with: an emptied list leaves the one it has (the validator refuses it
        // first, with a message).
        if (Tidy(cancelReasons) is { Count: > 0 } reasons)
            CancelReasonChoices = reasons;
        DuplicateWindowDays = duplicateWindowDays;
    }

    private static List<string> Tidy(IEnumerable<string> choices) =>
        [
            .. choices
                .Select(choice => OrderText.Clean(choice, ChoiceMaxLength))
                .OfType<string>()
                .Distinct(StringComparer.Ordinal),
        ];

    /// <summary>ikas refused the connection: no turn asks it again until it is connected anew. The first refusal's time stays.</summary>
    public void ConnectionRefused(DateTimeOffset at) => ConnectionRefusedAt ??= at;

    /// <summary>The store was connected again: the next turn reads.</summary>
    public void ConnectionRestored() => ConnectionRefusedAt = null;

    public static OrderTrackingSettings Start(DateTimeOffset importFrom) => new() { ImportFrom = importFrom };

    public void SetImportFrom(DateTimeOffset importFrom) => ImportFrom = importFrom;

    public void CatalogSynced(string merchantId, DateTimeOffset at)
    {
        MerchantId = merchantId;
        CatalogSyncedAt = at;
        CatalogAsked = false;
    }

    public void AskForCatalog() => CatalogAsked = true;

    /// <summary>
    /// The next sync reads every web order since <see cref="ImportFrom"/> again — after a variant mapping changed, so the
    /// orders already here are filed by the new one.
    /// </summary>
    public void RereadOrders()
    {
        OrdersCheckedUntil = null;
        RereadRequests++;
    }
}
