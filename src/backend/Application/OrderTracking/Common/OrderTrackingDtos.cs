using KuyumSmart.Application.Common.UserNames;
using KuyumSmart.Application.OrderTracking.Dhl;
using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Application.OrderTracking.Common;

/// <summary>One piece of an order, with what the tenant decided about its product.</summary>
/// <param name="ThumbnailUrl">The product's picture, small — null when the tenant's store is not known yet.</param>
/// <param name="Fulfilment">From the catalogue: picked off the shelf or drawn for the order. Null when not decided.</param>
/// <param name="StageId">The piece's stage; null with none, and after the tenant deleted its stage.</param>
/// <param name="StageName">
/// The piece's stage, read live so a rename follows; after the stage was deleted, the name the piece kept, with no
/// stage id and no colour. Null only for a piece with no stage at all.
/// </param>
/// <param name="StageColor">
/// The colour the tenant gave the piece's stage; null with no stage, and for a deleted one.
/// </param>
/// <param name="StageSetAt">When the piece entered its stage — "P18 · 18.10".</param>
/// <param name="IsMatch">The list's filters or its letters chose this piece — the row shows why the order came.</param>
/// <param name="Choices">
/// Every value chosen for the piece, in its order, each with its column and the web-shop option it was picked in:
/// "1. CHARM" Nazar and "2. CHARM" Kalp are two figures; an option no column takes is Ignored.
/// </param>
public sealed record TrackedOrderLineDto(
    int Id,
    int? CatalogProductId,
    string ProductName,
    string? ThumbnailUrl,
    string? ImageUrl,
    int Quantity,
    decimal UnitPrice,
    string? Personalization,
    IReadOnlyList<LineChoice> Choices,
    bool FontByImage,
    int? StageId,
    string? StageName,
    StageColor? StageColor,
    CatalogFulfilment? Fulfilment,
    string? KindName,
    DateTimeOffset? StageSetAt,
    bool IsMatch
);

/// <summary>An order as the list shows it.</summary>
/// <param name="ShippedAt">The day the parcel went to the carrier, as the tenant's midnight; null while none is said. Never after today, and — typed after the parcel went — may be before the order's own day.</param>
/// <param name="DelayDays">Tenant days it has waited to go: from the day it was due to leave (its ship-after day, if later than the order) to its shipping — to today while it is still here. Null for a closed order whose leaving day the web shop did not say.</param>
/// <param name="CallBackOn">The day to call the customer again — the order's one plan, null with none. "Aranacaklar" lists the order for it, the row shows it.</param>
/// <param name="CallBackInDays">Days from today to <paramref name="CallBackOn"/>: 0 is today, negative is overdue, null with no plan. Counted on the tenant's day, so the screen never guesses it from the browser's clock.</param>
/// <param name="CallBackNote">Why to call on that day, in the words of whoever set it; null with none, and always null without a <paramref name="CallBackOn"/>.</param>
/// <param name="CustomerId">The WhatsApp customer to open: the order's own, else the record of its phone and name (a web order of a known customer); null for a web customer with no record.</param>
/// <param name="MarkedUpdatedAt">When the tenant marked the order "Güncellendi"; null while it is not marked.</param>
/// <param name="Duplicates">Other orders of the same customer that look like this one taken twice; empty when none.</param>
/// <param name="Created">When the order came into the panel — typed, or brought in by the sync.</param>
/// <param name="CreatedBy">Who typed it in; null for the sync's.</param>
/// <param name="LastActivity">The latest step of its timeline — the list's "Son işlem".</param>
/// <param name="HasChannelConflict">"Çakışma": a web order cancelled or returned here while ikas has closed it neither way — still open there, or its parcel has left (<see cref="TrackedOrder.InChannelConflict"/>).</param>
/// <param name="HasDhlConflict">"DHL çakışma": a cancelled order of either channel that holds a parcel of DHL's export — a parcel to stop, or one that came back to take the match off (<see cref="TrackedOrder.InDhlConflict"/>). Apart from <paramref name="HasChannelConflict"/>: its answer is with DHL, and an order may be in both.</param>
/// <param name="ChannelStatus">The web shop's own status of a web order, as of the latest sync — whatever status the panel holds. The conflict's urgency reads off it: a cancel's parcel has left when it is Shipped or Delivered. Null for a typed order.</param>
/// <param name="CancelReason">Why a cancelled order was cancelled — one of the tenant's list, or "ikas'ta iptal edildi"; null for an order that is not cancelled.</param>
/// <param name="CancelNote">What the tenant wrote beside the reason; null when it wrote none.</param>
/// <param name="CarrierStep">Where DHL says the order's parcel is — finer than <paramref name="Status"/>; null while the order holds no parcel of DHL's export.</param>
/// <param name="CarrierStatusText">DHL's sentence as written ("Teslim Edilemedi"); null with <paramref name="CarrierStep"/>.</param>
/// <param name="CarrierStatusAt">When DHL's step or sentence last changed — the day the row shows beside the sentence; null with <paramref name="CarrierStep"/>.</param>
/// <param name="DhlParcelId">The parcel of DHL's export the order holds — the Kargolar page's; null while it holds none.</param>
public sealed record TrackedOrderListItemDto(
    int Id,
    int Number,
    OrderChannel Channel,
    OrderKind Kind,
    TrackedOrderStatus Status,
    string? ExternalOrderNumber,
    DateTimeOffset OrderedAt,
    DateOnly? SpecialShipDate,
    bool IsUrgent,
    string CustomerName,
    string Phone,
    string City,
    string District,
    int CustomerOrderCount,
    decimal Total,
    OrderPaymentMethod? PaymentMethod,
    string? PaymentNote,
    int? PaymentNoteId,
    string? Note,
    string? GiftNote,
    string? TrackingNumber,
    string? TrackingLink,
    DateTimeOffset? ShippedAt,
    int? DelayDays,
    IReadOnlyList<TrackedOrderLineDto> Lines,
    DateOnly? CallBackOn,
    int? CallBackInDays,
    string? CallBackNote,
    OrderPaymentStatus? PaymentStatus,
    string CustomerKey,
    int? CustomerId,
    DateTimeOffset? MarkedUpdatedAt,
    IReadOnlyList<DuplicateOrderDto> Duplicates,
    DateTimeOffset Created,
    UserDisplay? CreatedBy,
    OrderActivityDto LastActivity,
    bool HasChannelConflict,
    bool HasDhlConflict,
    TrackedOrderStatus? ChannelStatus,
    string? CancelReason,
    string? CancelNote,
    CarrierStep? CarrierStep,
    string? CarrierStatusText,
    DateTimeOffset? CarrierStatusAt,
    int? DhlParcelId
);

/// <summary>An order's latest step: what it was, when, and who took it — null <paramref name="By"/>: the web shop's sync.</summary>
public sealed record OrderActivityDto(TrackedOrderEventKind Kind, DateTimeOffset At, UserDisplay? By);

/// <summary>The tenant called the customer.</summary>
/// <param name="CanDelete">This caller may take the call out: the one who logged it, or the tenant's owner.</param>
public sealed record TrackedOrderCallDto(
    int Id,
    DateTimeOffset CalledAt,
    string? Note,
    bool CanDelete,
    UserDisplay? CalledBy
);

/// <summary>One step of an order's timeline. Null <paramref name="By"/>: the web shop's sync.</summary>
public sealed record TrackedOrderEventDto(
    TrackedOrderEventKind Kind,
    DateTimeOffset At,
    string? Detail,
    UserDisplay? By
);

/// <summary>Another order this one is tied to — the one a resend or a repair was made from, or made from it.</summary>
public sealed record OrderLinkDto(int Id, int Number, OrderKind Kind, TrackedOrderStatus Status);

/// <summary>
/// Another order this one may duplicate (<see cref="OrderDuplicates"/>) — always a new sale, so no kind: its number, its
/// order day and where it stands, as the "Mükerrer olabilir" words name it.
/// </summary>
public sealed record DuplicateOrderDto(int Id, int Number, TrackedOrderStatus Status, DateTimeOffset OrderedAt);

/// <summary>An order in full: everything on the list, and its address, notes, parcel, calls and timeline.</summary>
/// <param name="RemainingCollection">"Kalan tahsilat": what DHL collects at the door of a WhatsApp order paid by bank transfer — 0 when the whole amount came by transfer; null for every other order.</param>
/// <param name="DuplicateDismissedAt">When the tenant said "Bu mükerrer değil" of the order; null while it has not — the drawer offers the dismissal, or taking it back.</param>
/// <param name="CustomerTenantNote">The tenant's note on the customer's record ("havale ister") — not the web customer's own note on the order.</param>
/// <param name="CustomerSales">The customer's purchases of either channel, this one included — as their drawer counts them — beside <paramref name="CustomerReturnCount"/> in the order drawer's return warning.</param>
/// <param name="CustomerOtherOrders">The customer's other WhatsApp orders, any state — the edit form asks before another name or phone moves them.</param>
/// <param name="CanResend">"İadeden yeniden sevk et" is offered: the order came back and has no resend that stands.</param>
/// <param name="CanRepair">"Tamir / bakım gönder" is offered: the order was delivered.</param>
/// <param name="CanDelete">"Siparişi sil" is offered (to the owner): a cancelled typed order nothing was made from.</param>
/// <param name="CanReopen">"Siparişi geri aç" is offered: the order is cancelled, and ikas has not cancelled it too.</param>
public sealed record TrackedOrderDetailDto(
    TrackedOrderListItemDto Order,
    bool IsManual,
    string AddressLine,
    string? CustomerNote,
    decimal ShippingFee,
    decimal? RemainingCollection,
    string? Carrier,
    DateTimeOffset? DeliveredAt,
    DateTimeOffset? ReturnedAt,
    DateTimeOffset? CancelledAt,
    DateTimeOffset? DuplicateDismissedAt,
    IReadOnlyList<TrackedOrderCallDto> Calls,
    IReadOnlyList<TrackedOrderEventDto> Events,
    int CustomerReturnCount,
    int CustomerSales,
    int CustomerOtherOrders,
    string? CustomerTenantNote,
    OrderLinkDto? Source,
    IReadOnlyList<OrderLinkDto> Copies,
    bool CanResend,
    bool CanRepair,
    bool CanDelete,
    bool CanReopen,
    DhlDoorGapDto? DhlDoorGap
);

/// <summary>A product of the catalogue: the web shop's half and the tenant's half.</summary>
public sealed record CatalogProductDto(
    int Id,
    string Name,
    string? ThumbnailUrl,
    string? ImageUrl,
    decimal? Price,
    string? PersonalizationPrompt,
    bool IsActive,
    int? KindId,
    IReadOnlyList<int> GroupIds,
    CatalogFulfilment? Fulfilment,
    IReadOnlyList<CatalogVariant> Variants
);

public sealed record ProductGroupDto(int Id, int KindId, string Name, int SortOrder);

public sealed record ProductKindDto(int Id, string Name, int SortOrder, IReadOnlyList<ProductGroupDto> Groups);

public sealed record ProductionStageDto(int Id, string Name, int SortOrder, StageColor Color);

/// <summary>Which line column a web-shop variant type fills, and how many catalogue products carry it.</summary>
public sealed record VariantMappingDto(int Id, string VariantTypeName, LineField Field, int ProductCount);

/// <summary>Where the sync stands.</summary>
/// <param name="IsConnected">The tenant's ikas store is connected — the sync and the catalogue need it.</param>
/// <param name="ConnectionRefusedAt">When ikas refused the connection; the sync waits for the store to be connected again.</param>
public sealed record OrderTrackingStatusDto(
    bool IsConnected,
    DateOnly ImportFrom,
    DateTimeOffset? OrdersCheckedUntil,
    DateTimeOffset? CatalogSyncedAt,
    DateTimeOffset? ConnectionRefusedAt
);

/// <summary>Where DHL's shipment export stands for the tenant.</summary>
/// <param name="On">The owner has turned reading DHL's export on.</param>
/// <param name="LastRefusedShipDay">The last shipping day whose rows are refused — the server's cutoff.</param>
/// <param name="MatchWindowDays">How many days apart a parcel and its order can be and still be tied.</param>
public sealed record DhlExportSetupDto(bool On, DateOnly LastRefusedShipDay, int MatchWindowDays);

/// <summary>Everything the panel's forms and its settings screen choose from, in one read.</summary>
/// <param name="Dhl">Whether DHL's shipment export is on, and the cutoff the server holds.</param>
/// <param name="SystemCancelReasons">The reasons a cancelled order may hold that are not on the tenant's list — the system's own ("ikas'ta iptal edildi"), nobody picks them; the order list's filter offers them beside the list.</param>
public sealed record OrderTrackingSetupDto(
    IReadOnlyList<ProductKindDto> Kinds,
    IReadOnlyList<ProductionStageDto> Stages,
    IReadOnlyList<VariantMappingDto> Mappings,
    OrderTrackingStatusDto Status,
    OrderChoicesDto Choices,
    IReadOnlyList<string> SystemCancelReasons,
    DhlExportSetupDto Dhl
);

/// <summary>One entry of a list the tenant keeps and an order is picked from — a cancel reason, a payment note.</summary>
/// <param name="IsActive">Offered to pick; off, it stays on the orders that hold it.</param>
public sealed record OrderChoiceDto(int Id, string Name, bool IsActive);

/// <summary>
/// The tenant's ready-made choices the order forms offer. The platings and the order notes are shortcuts — the boxes
/// still take any text. The cancel reasons and the payment notes are lists an order is picked from, one entry each.
/// </summary>
/// <param name="DuplicateWindowDays">How many days apart two orders of one customer can be and still be offered as a possible duplicate.</param>
public sealed record OrderChoicesDto(
    IReadOnlyList<string> PlatingChoices,
    IReadOnlyList<string> OrderNoteChoices,
    IReadOnlyList<OrderChoiceDto> CancelReasons,
    IReadOnlyList<OrderChoiceDto> PaymentNotes,
    int DuplicateWindowDays
);
