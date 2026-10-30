using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Application.OrderTracking.Reports;

/// <summary>
/// The owner's report on the order panel: the window it read, its figures beside the window before and the same dates a
/// year earlier, and the series and breakdowns its charts draw. Every figure is defined in
/// <see cref="OrderTrackingReportBuilder"/>.
/// </summary>
/// <param name="FirstOrderDay">The tenant day of the earliest stored order — the panel holds nothing before it.</param>
public sealed record OrderTrackingReportDto(
    DateOnly From,
    DateOnly To,
    DateOnly Today,
    DateOnly? FirstOrderDay,
    ReportWindowDto PreviousWindow,
    ReportWindowDto LastYearWindow,
    ReportFiguresDto Current,
    ReportFiguresDto Previous,
    ReportFiguresDto LastYear,
    IReadOnlyList<ReportDayDto> Days,
    IReadOnlyList<ReportPaymentDto> Payments,
    ReportNowDto Now,
    ReportShippingDto Shipping,
    IReadOnlyList<ReportHourDto> Hours,
    IReadOnlyList<ReportCalendarDayDto> Calendar,
    IReadOnlyList<ReportShareDto> Kinds,
    IReadOnlyList<ReportShareDto> Groups,
    IReadOnlyList<ReportShareDto> Fulfilment,
    IReadOnlyList<ReportShareDto> Plating,
    IReadOnlyList<ReportProductDto> Products,
    IReadOnlyList<ReportCityDto> Cities,
    IReadOnlyList<ReportReasonDto> CancelReasons,
    ReportCustomersDto Customers,
    ReportRecordsDto Records
);

/// <summary>The days a comparison column covers, both ends included — named here, so the page never recounts them.</summary>
public sealed record ReportWindowDto(DateOnly From, DateOnly To);

/// <summary>A window's figures.</summary>
/// <param name="Orders">New sales placed, cancelled ones left out.</param>
/// <param name="Placed">New sales placed, cancelled ones included — what the cancel and return rates are out of.</param>
/// <param name="Pieces">The pieces of <paramref name="Orders"/>.</param>
/// <param name="Revenue">The totals of every order placed, any kind, neither cancelled nor returned.</param>
/// <param name="RevenueOrders">How many orders <paramref name="Revenue"/> adds up.</param>
/// <param name="AverageShipDays">The mean days to the carrier of the orders shipped in the window; null when none.</param>
public sealed record ReportFiguresDto(
    int Orders,
    int Placed,
    int Pieces,
    decimal Revenue,
    int RevenueOrders,
    int WebOrders,
    int WhatsAppOrders,
    decimal WebRevenue,
    decimal WhatsAppRevenue,
    int Cancelled,
    int Returned,
    int Resends,
    int Repairs,
    double? AverageShipDays
);

/// <summary>One tenant day of the window, and the same date a year earlier.</summary>
public sealed record ReportDayDto(
    DateOnly Day,
    int WebOrders,
    int WhatsAppOrders,
    decimal Revenue,
    int LastYearOrders,
    decimal LastYearRevenue
);

/// <summary>A payment method's orders in the window — null is an order that named none.</summary>
/// <param name="Settled">
/// New sales whose outcome is known — delivered, returned or cancelled: what a loss rate is out of, since a refusal at
/// the door shows only once the parcel reached it.
/// </param>
public sealed record ReportPaymentDto(
    OrderPaymentMethod? Method,
    int Orders,
    decimal Revenue,
    int Cancelled,
    int Returned,
    int Settled
);

/// <summary>How many orders took a number of days — to the carrier, or waiting so far.</summary>
public sealed record ReportCountDto(int Days, int Orders);

/// <summary>
/// A production stage's pieces on orders still in the tenant's hands, and how long the oldest has stood on it.
/// The row with no stage is the pieces nobody has moved yet.
/// </summary>
public sealed record ReportStageDto(int? StageId, string? Name, int Pieces, int? OldestDays);

/// <summary>The tenant as it stands today, whatever window the report reads.</summary>
/// <param name="Waiting">Orders still in the tenant's hands — any kind, not handed to the carrier.</param>
/// <param name="NormalDays">
/// The days nine orders in ten of the last 90 days took to the carrier; null below twenty such orders.
/// </param>
/// <param name="LongWaiting">Orders still in the tenant's hands longer than <paramref name="NormalDays"/>.</param>
/// <param name="CallsDue">Orders still in the tenant's hands whose call-back day has come.</param>
/// <param name="AwaitingPayments">WhatsApp orders, not cancelled, whose money is still awaited.</param>
public sealed record ReportNowDto(
    int TodayWeb,
    int TodayWhatsApp,
    int Waiting,
    int? OldestWaitingDays,
    int? NormalDays,
    int LongWaiting,
    int CallsDue,
    int AwaitingPayments,
    decimal AwaitingAmount,
    IReadOnlyList<ReportCountDto> WaitingByDays,
    IReadOnlyList<ReportStageDto> Stages
);

/// <summary>A week's parcels — Monday to Sunday by the day they shipped — and their days to the carrier.</summary>
public sealed record ReportShipWeekDto(DateOnly WeekStart, int Orders, int MedianDays, int P90Days);

/// <summary>Days to the carrier: the window's spread, and every week of the stored history.</summary>
public sealed record ReportShippingDto(
    IReadOnlyList<ReportCountDto> Distribution,
    int? MedianDays,
    int? P90Days,
    IReadOnlyList<ReportShipWeekDto> Weeks
);

/// <summary>Orders placed in one hour of one weekday of the window, by the tenant's clock; empty cells are not sent.</summary>
/// <param name="IsoWeekday">1 is Monday, 7 Sunday.</param>
public sealed record ReportHourDto(OrderChannel Channel, int IsoWeekday, int Hour, int Orders);

/// <summary>A day of the last 364 that had orders.</summary>
public sealed record ReportCalendarDayDto(DateOnly Day, int Orders);

/// <summary>
/// A slice of the window's pieces — a kind, a group, stock or drawing (<c>Stock</c> / <c>Drawing</c>), a plating. Null
/// is the pieces with none.
/// </summary>
public sealed record ReportShareDto(string? Name, int Pieces);

/// <summary>A product's pieces in the window — a web-shop line the catalogue never knew is a product of its own.</summary>
/// <param name="Revenue">The pieces' worth on orders neither cancelled nor returned.</param>
/// <param name="CancelledOrReturned">Its pieces on new sales of the window since cancelled or returned.</param>
public sealed record ReportProductDto(
    int? CatalogProductId,
    string Name,
    string? ImageUrl,
    string? Kind,
    int Pieces,
    decimal Revenue,
    int CancelledOrReturned
);

/// <summary>A province's orders in the window, and their ciro.</summary>
public sealed record ReportCityDto(string City, int Orders, decimal Revenue);

/// <summary>A reason the window's cancelled sales were cancelled for, and how many were — the tenant's list, or ikas's own.</summary>
public sealed record ReportReasonDto(string Reason, int Orders);

/// <summary>A customer of the window, named by their latest order; <paramref name="CustomerId"/> is a WhatsApp record.</summary>
public sealed record ReportCustomerDto(
    string CustomerKey,
    string Name,
    OrderChannel Channel,
    int? CustomerId,
    int Orders,
    decimal Revenue
);

/// <summary>The window's orders by whether it was the customer's first, and the ten customers with the most.</summary>
public sealed record ReportCustomersDto(int NewOrders, int ReturningOrders, IReadOnlyList<ReportCustomerDto> Top);

/// <summary>A best stretch — its first day (a week's Monday, a month's 1st) and its figure.</summary>
public sealed record ReportRecordDto(DateOnly Start, decimal Value);

/// <summary>The best day, week and month of the stored history, by orders and by ciro; null before the first order.</summary>
public sealed record ReportRecordsDto(
    ReportRecordDto? DayByOrders,
    ReportRecordDto? DayByRevenue,
    ReportRecordDto? WeekByOrders,
    ReportRecordDto? WeekByRevenue,
    ReportRecordDto? MonthByOrders,
    ReportRecordDto? MonthByRevenue
);
