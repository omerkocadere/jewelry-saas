using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Application.OrderTracking.Dhl;

/// <summary>A row of DHL's report that could not be read as a parcel, as the upload's summary names it.</summary>
/// <param name="RowNumber">The sheet's row, as Excel numbers it — known only in the answer to the upload itself.</param>
/// <param name="TrackingNumber"><c>GONDERI NO</c> of the row, as written.</param>
/// <param name="Reason">What kept the row from being a parcel — known only in the answer to the upload itself.</param>
public sealed record DhlUnreadRowDto(int? RowNumber, string TrackingNumber, DhlUnreadReason? Reason);

/// <summary>
/// One upload of DHL's export, summed up: what the file held and what became of its rows. <see cref="Rows"/> is
/// <see cref="Tied"/> + <see cref="Updated"/> + <see cref="Waiting"/> + <see cref="Skipped"/> + <see cref="Unreadable"/>.
/// </summary>
/// <param name="UploadedBy">The name of the person who uploaded it; null when the account is gone.</param>
/// <param name="Rows">The distinct parcels the file held (tied, updated and waiting, each once), plus the rows shipped on or before the cutoff and the unreadable rows.</param>
/// <param name="Tied">Rows whose parcel tied itself to an order this time.</param>
/// <param name="Updated">Rows whose parcel was tied already, its order(s) updated from the row.</param>
/// <param name="Waiting">Rows whose parcel waits for a person.</param>
/// <param name="Dismissed">Rows whose parcel a person had set aside: brought up to date, and left alone.</param>
/// <param name="Skipped">Rows shipped on or before <paramref name="LastRefusedShipDay"/>, not processed.</param>
/// <param name="Unreadable">Rows with a tracking number that could not be read as a parcel, each in <paramref name="UnreadRows"/>.</param>
/// <param name="LastRefusedShipDay">The cutoff as it stood for this upload.</param>
/// <param name="RangeFrom">The first day the report covered — its title's, else its earliest ship day; null with <paramref name="RangeTo"/> when it named none.</param>
/// <param name="RangeTo">The last day the report covered.</param>
public sealed record DhlUploadDto(
    int Id,
    DateTimeOffset UploadedAt,
    string? UploadedBy,
    string FileName,
    int Rows,
    int Tied,
    int Updated,
    int Waiting,
    int Dismissed,
    int Skipped,
    int Unreadable,
    IReadOnlyList<DhlUnreadRowDto> UnreadRows,
    DateOnly LastRefusedShipDay,
    DateOnly? RangeFrom,
    DateOnly? RangeTo
);

/// <summary>An order offered for a parcel, as the Kargolar page shows it beside DHL's figures.</summary>
/// <param name="CustomerName">The order's customer, as typed — compared against the parcel's recipient by name agreement.</param>
/// <param name="OrderedOn">The tenant's calendar day it was placed.</param>
/// <param name="ExpectedDoorAmount">What DHL is to collect at the door for this order; null when the order does not say how it is paid.</param>
/// <param name="Total">Lines plus shipping fee.</param>
/// <param name="ShippedByHand">
/// A WhatsApp order a person marked shipped (or further) by hand — "elle Kargoda": tied, DHL's parcel takes the place of
/// what was typed.
/// </param>
public sealed record DhlSuggestedOrderDto(
    int Id,
    int Number,
    string CustomerName,
    string City,
    DateOnly OrderedOn,
    OrderChannel Channel,
    OrderPaymentMethod? PaymentMethod,
    decimal? ExpectedDoorAmount,
    decimal Total,
    bool ShippedByHand
);

/// <summary>
/// An order, or the several of one customer sent in one box, offered for a parcel, with what agrees (<see cref="DhlSuggestion"/>).
/// </summary>
/// <param name="OrdersAmount">What the offered orders expect at the door, summed — beside the parcel's own figure.</param>
/// <param name="Rivals">
/// How many other offers for the parcel are exactly as good (<see cref="DhlSuggestion.Rivals"/>): above 0, this one is
/// not the obvious order, and the list does not offer to tie it with one tap.
/// </param>
public sealed record DhlSuggestionDto(
    IReadOnlyList<DhlSuggestedOrderDto> Orders,
    NameAgreement Name,
    bool CityAgrees,
    bool AmountAgrees,
    decimal OrdersAmount,
    int Rivals
);

/// <summary>An order holding a DHL parcel, as the Kargolar list names it: "#2822", opening the order.</summary>
/// <param name="ExpectedDoorAmount">What DHL is to collect at the door for this order; null when the order does not say how it is paid.</param>
public sealed record DhlTiedOrderDto(int Id, int Number, decimal? ExpectedDoorAmount);

/// <summary>
/// A tied parcel whose orders expect another amount at the door than DHL collected — "biz ₺1.259, DHL ₺0": either the
/// customer paid some other way and the order still says otherwise, or nobody collected it. Present only while the two
/// differ, so it clears itself when the order is put right.
/// </summary>
/// <param name="Dhl">What DHL collected at the door of the parcel (<c>KAPIDA TAHSILAT BEDELI</c>).</param>
/// <param name="Orders">What the orders holding the parcel expect at the door, summed — the several of one box together.</param>
public sealed record DhlDoorGapDto(decimal Dhl, decimal Orders);

/// <summary>A parcel of DHL's export in the Kargolar list: as DHL last said it, and where it stands with the orders.</summary>
/// <param name="Orders">The orders holding the parcel, lowest number first; none while it waits.</param>
/// <param name="WaitReason">Why it waits for a person — or <see cref="DhlWaitReason.Dismissed"/> when a person set it aside; null once it is tied.</param>
/// <param name="WaitOrderNumber">The number of the order a wait is beside (<see cref="DhlParcel.WaitOrderId"/>) — null for a wait that names none, and for an order that is gone.</param>
/// <param name="Best">The best order(s) to offer a waiting parcel; null when none is worth offering, and for a parcel that is tied.</param>
/// <param name="DoorGap">What the tied orders expect at the door against what DHL collected, while the two differ; null while the parcel waits, when they agree, and when a tied order does not say how it is paid.</param>
public sealed record DhlParcelListItemDto(
    int Id,
    string TrackingNumber,
    DateOnly ShippedOn,
    string RecipientName,
    string City,
    decimal DoorAmount,
    CarrierStep Step,
    string StatusText,
    IReadOnlyList<DhlTiedOrderDto> Orders,
    DhlWaitReason? WaitReason,
    int? WaitOrderNumber,
    DhlSuggestionDto? Best,
    DhlDoorGapDto? DoorGap
);

/// <summary>Where the tenant's parcels stand, whatever a filter shows — the counts over the Kargolar list and on its tabs.</summary>
/// <param name="Waiting">Parcels waiting for a person, from every upload — not the ones a person set aside.</param>
/// <param name="Tied">Parcels tied to their orders.</param>
/// <param name="Uploads">Uploads the journal holds.</param>
/// <param name="Dismissed">Parcels a person set aside ("Yok sayılanlar").</param>
/// <param name="DoorGaps">Tied parcels with a door gap (<see cref="DhlDoorGapDto"/>) — the chip over the Bağlı list, counted by the rule of the list it opens.</param>
public sealed record DhlCountsDto(int Waiting, int Tied, int Uploads, int DoorGaps, int Dismissed);
