using KuyumSmart.Application.Reports.GetSalesReport;
using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Application.OrderTracking.Reports;

/// <summary>The stretch of time a report reads.</summary>
public enum ReportPeriod
{
    Last7Days = 1,
    ThisWeek = 2,
    ThisMonth = 3,
    Last30Days = 4,
    Last3Months = 5,
    ThisYear = 6,

    /// <summary>The two days the reader picked.</summary>
    Custom = 7,
}

/// <summary>The tenant days a report reads, both ends included.</summary>
public sealed record ReportWindow(DateOnly From, DateOnly To)
{
    /// <summary>The longest window a report reads — a year and a little, so "Bu yıl" on 31 December still fits.</summary>
    public const int MaxDays = 400;

    public int Days => To.DayNumber - From.DayNumber + 1;

    /// <summary>
    /// The window a period stands for, every preset ending today. A custom one is taken as given — the validator has
    /// already held it to <see cref="MaxDays"/> and its order.
    /// </summary>
    public static ReportWindow Resolve(ReportPeriod period, DateOnly today, DateOnly? from, DateOnly? to) =>
        period switch
        {
            ReportPeriod.Last7Days => new(today.AddDays(-6), today),
            ReportPeriod.ThisWeek => new(SalesCalendar.StartOfWeek(today), today),
            ReportPeriod.ThisMonth => new(SalesCalendar.StartOfMonth(today), today),
            ReportPeriod.Last30Days => new(today.AddDays(-29), today),
            ReportPeriod.Last3Months => new(today.AddMonths(-3).AddDays(1), today),
            ReportPeriod.ThisYear => new(new DateOnly(today.Year, 1, 1), today),
            ReportPeriod.Custom => new(from!.Value, to!.Value),
            _ => throw new ArgumentOutOfRangeException(nameof(period), period, null),
        };

    /// <summary>The window as long as this one, ending the day before it starts.</summary>
    public ReportWindow Previous() => new(From.AddDays(-Days), From.AddDays(-1));

    /// <summary>The same dates a year earlier — 29 February falls on the 28th.</summary>
    public ReportWindow YearAgo() => new(From.AddYears(-1), To.AddYears(-1));

    public bool Contains(DateOnly day) => day >= From && day <= To;
}

/// <summary>A piece of an order, as much of it as the report reads.</summary>
/// <param name="Platings">Every plating the piece holds, in the order it was picked; empty for one with none written.</param>
/// <param name="OnDeletedStage">
/// The tenant deleted the stage the piece stood on (it holds the stage's name and no stage id): that stage's work is
/// over, so the report counts the piece in no stage row.
/// </param>
public sealed record ReportLine(
    int? CatalogProductId,
    string ProductName,
    string? ImageId,
    int Quantity,
    decimal LineTotal,
    IReadOnlyList<string> Platings,
    int? StageId,
    DateTimeOffset? StageSetAt,
    bool OnDeletedStage = false
);

/// <summary>An order, as much of it as the report reads.</summary>
public sealed record ReportOrder(
    int Id,
    OrderChannel Channel,
    OrderKind Kind,
    TrackedOrderStatus Status,
    DateTimeOffset OrderedAt,
    DateOnly? SpecialShipDate,
    DateTimeOffset? ShippedAt,
    DateTimeOffset? CancelledAt,
    DateTimeOffset? DeliveredAt,
    decimal Total,
    OrderPaymentMethod? PaymentMethod,
    OrderPaymentStatus? PaymentStatus,
    string City,
    string CustomerKey,
    string CustomerName,
    int? CustomerId,
    int CustomerOrderCount,
    DateOnly? CallBackOn,
    string? CancelReason,
    SystemCancelReason? CancelSystemReason,
    IReadOnlyList<ReportLine> Lines
);

/// <summary>A catalogue product with the tenant's filing of it: its kind, groups and stock-or-drawing.</summary>
public sealed record ReportCatalogProduct(
    int Id,
    string Name,
    string? ImageId,
    string? Kind,
    CatalogFulfilment? Fulfilment,
    IReadOnlyList<string> Groups
);

public sealed record ReportStage(int Id, string Name);

/// <summary>Everything a report is built from — the tenant's stored orders and what names their pieces.</summary>
/// <param name="MerchantId">The web shop's picture host, for the products' thumbnails; null without a connection.</param>
public sealed record ReportInput(
    IReadOnlyList<ReportOrder> Orders,
    IReadOnlyList<ReportCatalogProduct> Catalog,
    IReadOnlyList<ReportStage> Stages,
    string? MerchantId
);
