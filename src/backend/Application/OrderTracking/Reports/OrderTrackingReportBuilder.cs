using System.Globalization;
using KuyumSmart.Application.OrderTracking.Common;
using KuyumSmart.Application.Reports.GetSalesReport;
using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Application.OrderTracking.Reports;

/// <summary>
/// The one place the owner's order report is defined — every figure, series and breakdown, read off the stored orders
/// in tenant days. No database: the handler hands it what it loaded, so each rule is tested on its own.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item><b>An order</b> is a new sale placed in the window, a cancelled one left out. A resend and a repair are their
/// own counts, never sales.</item>
/// <item><b>Ciro</b> is the total — pieces and shipping — of every order placed in the window, any kind, that was
/// neither cancelled nor returned: a returned parcel brought no money, its resend did, on its own day.</item>
/// <item><b>Days to the carrier</b> are <see cref="TrackedOrderReadModel.DelayDays(TrackedOrder, DateOnly)"/> of a
/// shipped order — the list's own figure — and an order is in the window it shipped in.</item>
/// </list>
/// </remarks>
public static class OrderTrackingReportBuilder
{
    public static OrderTrackingReportDto Build(ReportInput input, ReportWindow window, DateOnly today)
    {
        var firstDay = input.Orders.Count == 0 ? (DateOnly?)null : input.Orders.Min(o => o.OrderedAt.TenantDay());
        var observedFrom = firstDay?.AddDays(ShipHorizonDays);
        var orders = input
            .Orders.Select(o => new Dated(o, o.OrderedAt.TenantDay(), ShipTimeOf(o, observedFrom, today)))
            .ToList();
        var placed = orders.Where(o => window.Contains(o.Day)).ToList();
        var counted = placed.Where(o => o.Counts).ToList();
        var catalog = input.Catalog.ToDictionary(p => p.Id);
        var pieces = counted
            .SelectMany(o => o.Order.Lines)
            .Select(l => new Piece(l, l.CatalogProductId is { } id ? catalog.GetValueOrDefault(id) : null))
            .ToList();

        return new OrderTrackingReportDto(
            window.From,
            window.To,
            today,
            firstDay,
            new ReportWindowDto(window.Previous().From, window.Previous().To),
            new ReportWindowDto(window.YearAgo().From, window.YearAgo().To),
            Figures(orders, window),
            Figures(orders, window.Previous()),
            Figures(orders, window.YearAgo()),
            Days(orders, window),
            Payments(orders, window),
            Now(orders, input.Stages, today),
            Shipping(orders, window),
            Hours(orders, window),
            Calendar(orders, today),
            Share(pieces, p => [p.Product?.Kind]),
            Share(pieces, p => p.Product is { Groups.Count: > 0 } product ? [.. product.Groups] : [null]),
            Share(pieces, p => [p.Product?.Fulfilment?.ToString()]),
            // A piece counts once under each plating it holds: the same one on the chain and on the charm is one row.
            // Compared as the report groups them, letter for letter, so a piece is never in one row twice.
            Share(pieces, p => p.Line.Platings.Count > 0 ? [.. p.Line.Platings.Distinct()] : [null]),
            Products(placed, catalog, input.MerchantId),
            Cities(counted),
            CancelReasons(placed),
            Customers(counted),
            Records(orders)
        );
    }

    /// <summary>
    /// How far back the tenant's normal pace to the carrier is read, and how many parcels it takes to call it normal —
    /// both judgment, recorded in <c>docs/DASHBOARD-THRESHOLDS.md</c>.
    /// </summary>
    private const int NormalWindowDays = 90;

    private const int NormalMinOrders = 20;

    /// <summary>
    /// The history's first days whose shipments are left out of every days-to-the-carrier figure. The import holds orders
    /// from its first day on, so a parcel shipped in the first weeks is there only if it was quick: counted, it would
    /// make the tenant look fast at the start and slower after. Three weeks covers Eli Star's slowest parcels (22 days,
    /// October 2026) — judgment, in <c>docs/DASHBOARD-THRESHOLDS.md</c>.
    /// </summary>
    public const int ShipHorizonDays = 21;

    /// <summary>Stage names read the way the tenant reads them everywhere: in Turkish alphabetical order.</summary>
    private static readonly StringComparer TurkishOrder = StringComparer.Create(new CultureInfo("tr-TR"), false);

    /// <summary>
    /// An order with its tenant day and, once it has shipped after the history's first weeks, its days to the carrier.
    /// </summary>
    private sealed record Dated(ReportOrder Order, DateOnly Day, int? ShipTime)
    {
        public bool IsSale => Order.Kind == OrderKind.NewSale;

        /// <summary>Counts as an order: a new sale, not cancelled.</summary>
        public bool Counts => IsSale && Order.Status != TrackedOrderStatus.Cancelled;

        /// <summary>Its total is ciro: any kind, neither cancelled nor returned.</summary>
        public bool Earns => Order.Status is not (TrackedOrderStatus.Cancelled or TrackedOrderStatus.Returned);

        public DateOnly? ShippedOn => Order.ShippedAt is { } at ? at.TenantDay() : null;
    }

    /// <summary>The list's "sevk gecikme" of an order — to the day it left, or to today while it is here.</summary>
    private static int? DelayDays(ReportOrder o, DateOnly today) =>
        TrackedOrderReadModel.DelayDays(
            o.OrderedAt,
            o.SpecialShipDate,
            o.Status,
            o.ShippedAt,
            o.CancelledAt,
            o.DeliveredAt,
            today
        );

    /// <summary>Days to the carrier of a shipped order — none for one shipped before <paramref name="observedFrom"/>.</summary>
    private static int? ShipTimeOf(ReportOrder o, DateOnly? observedFrom, DateOnly today) =>
        o.ShippedAt is { } at && at.TenantDay() >= observedFrom ? DelayDays(o, today) : null;

    private static int PiecesOf(IEnumerable<Dated> orders) => orders.Sum(o => o.Order.Lines.Sum(l => l.Quantity));

    private static decimal RevenueOf(IEnumerable<Dated> orders) => orders.Where(o => o.Earns).Sum(o => o.Order.Total);

    private static ReportFiguresDto Figures(IReadOnlyList<Dated> all, ReportWindow window)
    {
        var placed = all.Where(o => window.Contains(o.Day)).ToList();
        var counted = placed.Where(o => o.Counts).ToList();
        var earning = placed.Where(o => o.Earns).ToList();
        var shipDays = all.Where(o => o.ShippedOn is { } d && window.Contains(d) && o.ShipTime is not null)
            .Select(o => o.ShipTime!.Value)
            .ToList();

        return new ReportFiguresDto(
            counted.Count,
            placed.Count(o => o.IsSale),
            PiecesOf(counted),
            RevenueOf(earning),
            earning.Count,
            counted.Count(o => o.Order.Channel == OrderChannel.Web),
            counted.Count(o => o.Order.Channel == OrderChannel.WhatsApp),
            RevenueOf(earning.Where(o => o.Order.Channel == OrderChannel.Web)),
            RevenueOf(earning.Where(o => o.Order.Channel == OrderChannel.WhatsApp)),
            placed.Count(o => o.IsSale && o.Order.Status == TrackedOrderStatus.Cancelled),
            placed.Count(o => o.IsSale && o.Order.Status == TrackedOrderStatus.Returned),
            placed.Count(o => o.Order.Kind == OrderKind.ResendAfterReturn),
            placed.Count(o => o.Order.Kind == OrderKind.Repair),
            shipDays.Count == 0 ? null : shipDays.Average()
        );
    }

    /// <summary>Every day of the window, an empty one included, beside the same date a year earlier.</summary>
    private static List<ReportDayDto> Days(IReadOnlyList<Dated> all, ReportWindow window)
    {
        var byDay = all.ToLookup(o => o.Day);

        return Enumerable
            .Range(0, window.Days)
            .Select(offset =>
            {
                var day = window.From.AddDays(offset);
                var on = byDay[day].ToList();
                var yearAgo = YearAgoDays(day).SelectMany(d => byDay[d]).ToList();
                return new ReportDayDto(
                    day,
                    on.Count(o => o.Counts && o.Order.Channel == OrderChannel.Web),
                    on.Count(o => o.Counts && o.Order.Channel == OrderChannel.WhatsApp),
                    RevenueOf(on),
                    yearAgo.Count(o => o.Counts),
                    RevenueOf(yearAgo)
                );
            })
            .ToList();
    }

    /// <summary>
    /// The days a year before <paramref name="day"/>: none for a 29 February, and the 28th after a leap year carries its
    /// 29th too — so the line adds up to the year-ago column (<see cref="ReportWindow.YearAgo"/>), never a day twice.
    /// </summary>
    private static IEnumerable<DateOnly> YearAgoDays(DateOnly day)
    {
        if (day is { Month: 2, Day: 29 })
            yield break;

        yield return day.AddYears(-1);
        if (day is { Month: 2, Day: 28 } && DateTime.IsLeapYear(day.Year - 1))
            yield return new DateOnly(day.Year - 1, 2, 29);
    }

    private static List<ReportPaymentDto> Payments(IReadOnlyList<Dated> all, ReportWindow window) =>
        all.Where(o => window.Contains(o.Day))
            .GroupBy(o => o.Order.PaymentMethod)
            .Select(g => new ReportPaymentDto(
                g.Key,
                g.Count(o => o.Counts),
                RevenueOf(g),
                g.Count(o => o.IsSale && o.Order.Status == TrackedOrderStatus.Cancelled),
                g.Count(o => o.IsSale && o.Order.Status == TrackedOrderStatus.Returned),
                g.Count(o =>
                    o.IsSale
                    && o.Order.Status
                        is TrackedOrderStatus.Delivered
                            or TrackedOrderStatus.Returned
                            or TrackedOrderStatus.Cancelled
                )
            ))
            .OrderByDescending(p => p.Orders)
            .ThenBy(p => p.Method is null)
            .ThenBy(p => p.Method)
            .ToList();

    /// <summary>
    /// The value <paramref name="q"/> of the way up the sorted values, by nearest rank: the median is the lower middle,
    /// the P90 the value nine in ten reach. Null for no values.
    /// </summary>
    internal static int? Rank(IReadOnlyCollection<int> values, double q)
    {
        if (values.Count == 0)
            return null;

        var sorted = values.Order().ToList();
        return sorted[(int)Math.Ceiling(q * sorted.Count) - 1];
    }

    private static ReportNowDto Now(IReadOnlyList<Dated> all, IReadOnlyList<ReportStage> stages, DateOnly today)
    {
        var recent = all.Where(o =>
                o.ShippedOn is { } d && d > today.AddDays(-NormalWindowDays) && o.ShipTime is not null
            )
            .Select(o => o.ShipTime!.Value)
            .ToList();
        var normal = recent.Count >= NormalMinOrders ? Rank(recent, 0.9) : null;

        // An open order always has a delay: it is still here, so it counts to today.
        var open = all.Where(o => o.Order.Status == TrackedOrderStatus.Open)
            .Select(o => (o.Order, Days: DelayDays(o.Order, today)!.Value))
            .ToList();
        var awaiting = all.Where(o =>
                o.Order.Channel == OrderChannel.WhatsApp
                && o.Order.Status != TrackedOrderStatus.Cancelled
                && o.Order.PaymentStatus == OrderPaymentStatus.Awaiting
            )
            .ToList();
        var placedToday = all.Where(o => o.Day == today && o.Counts).ToList();

        return new ReportNowDto(
            placedToday.Count(o => o.Order.Channel == OrderChannel.Web),
            placedToday.Count(o => o.Order.Channel == OrderChannel.WhatsApp),
            open.Count,
            open.Count == 0 ? null : open.Max(o => o.Days),
            normal,
            normal is { } n ? open.Count(o => o.Days > n) : 0,
            open.Count(o => o.Order.CallBackOn is { } on && on <= today),
            awaiting.Count,
            awaiting.Sum(o => o.Order.Total),
            open.GroupBy(o => o.Days).Select(g => new ReportCountDto(g.Key, g.Count())).OrderBy(c => c.Days).ToList(),
            Stages(open.SelectMany(o => o.Order.Lines).ToList(), stages, today)
        );
    }

    /// <summary>
    /// Every stage the tenant has, by name, with the pieces of open orders on it; then the pieces on none, when there
    /// are any. A piece on a deleted stage is in no row: that stage's work is over, and it is not "none" either.
    /// </summary>
    private static List<ReportStageDto> Stages(
        IReadOnlyList<ReportLine> lines,
        IReadOnlyList<ReportStage> stages,
        DateOnly today
    )
    {
        var byStage = lines.ToLookup(l => l.StageId);
        var rows = stages
            .OrderBy(s => s.Name, TurkishOrder)
            .Select(s =>
            {
                var on = byStage[s.Id].ToList();
                var setDays = on.Where(l => l.StageSetAt is not null)
                    .Select(l => l.StageSetAt!.Value.TenantDay())
                    .ToList();
                return new ReportStageDto(
                    s.Id,
                    s.Name,
                    on.Sum(l => l.Quantity),
                    setDays.Count == 0 ? null : today.DayNumber - setDays.Min().DayNumber
                );
            })
            .ToList();

        var unstaged = byStage[null].Where(l => !l.OnDeletedStage).Sum(l => l.Quantity);
        if (unstaged > 0)
            rows.Add(new ReportStageDto(null, null, unstaged, null));

        return rows;
    }

    private static ReportShippingDto Shipping(IReadOnlyList<Dated> all, ReportWindow window)
    {
        var shipped = all.Where(o => o.ShippedOn is not null && o.ShipTime is not null).ToList();
        var inWindow = shipped.Where(o => window.Contains(o.ShippedOn!.Value)).Select(o => o.ShipTime!.Value).ToList();

        return new ReportShippingDto(
            inWindow.GroupBy(d => d).Select(g => new ReportCountDto(g.Key, g.Count())).OrderBy(c => c.Days).ToList(),
            Rank(inWindow, 0.5),
            Rank(inWindow, 0.9),
            shipped
                .GroupBy(o => SalesCalendar.StartOfWeek(o.ShippedOn!.Value))
                .OrderBy(g => g.Key)
                .Select(g =>
                {
                    var days = g.Select(o => o.ShipTime!.Value).ToList();
                    return new ReportShipWeekDto(g.Key, days.Count, Rank(days, 0.5)!.Value, Rank(days, 0.9)!.Value);
                })
                .ToList()
        );
    }

    /// <summary>A piece of a counted order, with the catalogue's filing of its product when it has one.</summary>
    private sealed record Piece(ReportLine Line, ReportCatalogProduct? Product);

    private static List<ReportHourDto> Hours(IReadOnlyList<Dated> all, ReportWindow window) =>
        all.Where(o => window.Contains(o.Day))
            .Select(o => (o.Order.Channel, At: o.Order.OrderedAt.AtTenant()))
            .GroupBy(o => (o.Channel, Weekday: ((int)o.At.DayOfWeek + 6) % 7 + 1, o.At.Hour))
            .Select(g => new ReportHourDto(g.Key.Channel, g.Key.Weekday, g.Key.Hour, g.Count()))
            .OrderBy(h => h.Channel)
            .ThenBy(h => h.IsoWeekday)
            .ThenBy(h => h.Hour)
            .ToList();

    /// <summary>The calendar's year: 52 whole weeks ending today.</summary>
    private const int CalendarDays = 364;

    private static List<ReportCalendarDayDto> Calendar(IReadOnlyList<Dated> all, DateOnly today) =>
        all.Where(o => o.Counts && o.Day > today.AddDays(-CalendarDays) && o.Day <= today)
            .GroupBy(o => o.Day)
            .OrderBy(g => g.Key)
            .Select(g => new ReportCalendarDayDto(g.Key, g.Count()))
            .ToList();

    /// <summary>
    /// The pieces by what <paramref name="slicesOf"/> files each under — several slices for a product in several
    /// groups or a piece in two platings, a null slice for none. Most pieces first, the null slice after its equals.
    /// </summary>
    private static List<ReportShareDto> Share(IReadOnlyList<Piece> pieces, Func<Piece, string?[]> slicesOf) =>
        pieces
            .SelectMany(p => slicesOf(p).Select(name => (Name: name, p.Line.Quantity)))
            .GroupBy(p => p.Name)
            .Select(g => new ReportShareDto(g.Key, g.Sum(p => p.Quantity)))
            .OrderByDescending(s => s.Pieces)
            .ThenBy(s => s.Name is null)
            .ThenBy(s => s.Name, TurkishOrder)
            .ToList();

    private static List<ReportProductDto> Products(
        IReadOnlyList<Dated> placed,
        IReadOnlyDictionary<int, ReportCatalogProduct> catalog,
        string? merchantId
    ) =>
        placed
            .Where(o => o.IsSale)
            .SelectMany(o => o.Order.Lines.Select(l => (Order: o, Line: l)))
            .GroupBy(x => x.Line.CatalogProductId is { } id ? $"#{id}" : x.Line.ProductName)
            .Select(g =>
            {
                var line = g.First().Line;
                var product = line.CatalogProductId is { } id ? catalog.GetValueOrDefault(id) : null;
                var counted = g.Where(x => x.Order.Counts).ToList();
                return new ReportProductDto(
                    line.CatalogProductId,
                    product?.Name ?? line.ProductName,
                    IkasImages.Url(merchantId, product?.ImageId ?? line.ImageId, IkasImages.Thumbnail),
                    product?.Kind,
                    counted.Sum(x => x.Line.Quantity),
                    counted.Where(x => x.Order.Earns).Sum(x => x.Line.LineTotal),
                    g.Where(x => x.Order.Order.Status is TrackedOrderStatus.Cancelled or TrackedOrderStatus.Returned)
                        .Sum(x => x.Line.Quantity)
                );
            })
            .OrderByDescending(p => p.Pieces)
            .ThenBy(p => p.Name, TurkishOrder)
            .ToList();

    private static List<ReportCityDto> Cities(IReadOnlyList<Dated> counted) =>
        counted
            .GroupBy(o => o.Order.City)
            .Select(g => new ReportCityDto(g.Key, g.Count(), RevenueOf(g)))
            .OrderByDescending(c => c.Orders)
            .ThenBy(c => c.City, TurkishOrder)
            .ToList();

    /// <summary>
    /// Why the window's cancelled sales were cancelled — each reason's orders, the most first. The same sales the
    /// figures' cancelled count (<see cref="ReportFiguresDto.Cancelled"/>) adds up, so the two always agree.
    /// </summary>
    private static List<ReportReasonDto> CancelReasons(IReadOnlyList<Dated> placed) =>
        placed
            .Where(o => o.IsSale && o.Order.Status == TrackedOrderStatus.Cancelled)
            .GroupBy(o =>
                o.Order.CancelReason
                ?? TrackedOrder.NameOf(o.Order.CancelSystemReason ?? SystemCancelReason.Unrecorded)
            )
            .Select(g => new ReportReasonDto(g.Key, g.Count()))
            .OrderByDescending(r => r.Orders)
            .ThenBy(r => r.Reason, TurkishOrder)
            .ToList();

    private const int TopCustomers = 10;

    private static ReportCustomersDto Customers(IReadOnlyList<Dated> counted) =>
        new(
            counted.Count(o => o.Order.CustomerOrderCount <= 1),
            counted.Count(o => o.Order.CustomerOrderCount > 1),
            counted
                .Where(o => o.Order.CustomerKey != "")
                .GroupBy(o => o.Order.CustomerKey)
                .Select(g =>
                {
                    var latest = g.MaxBy(o => o.Order.OrderedAt)!.Order;
                    return new ReportCustomerDto(
                        g.Key,
                        latest.CustomerName,
                        latest.Channel,
                        latest.CustomerId,
                        g.Count(),
                        RevenueOf(g)
                    );
                })
                .OrderByDescending(c => c.Orders)
                .ThenByDescending(c => c.Revenue)
                .ThenBy(c => c.Name, TurkishOrder)
                .Take(TopCustomers)
                .ToList()
        );

    private static ReportRecordsDto Records(IReadOnlyList<Dated> all)
    {
        ReportRecordDto? Best(Func<Dated, DateOnly> startOf, Func<IEnumerable<Dated>, decimal> valueOf) =>
            all.GroupBy(startOf)
                .Select(g => new ReportRecordDto(g.Key, valueOf(g)))
                .Where(r => r.Value > 0)
                .OrderByDescending(r => r.Value)
                .ThenBy(r => r.Start)
                .FirstOrDefault();

        static decimal Orders(IEnumerable<Dated> orders) => orders.Count(o => o.Counts);

        return new ReportRecordsDto(
            Best(o => o.Day, Orders),
            Best(o => o.Day, RevenueOf),
            Best(o => SalesCalendar.StartOfWeek(o.Day), Orders),
            Best(o => SalesCalendar.StartOfWeek(o.Day), RevenueOf),
            Best(o => SalesCalendar.StartOfMonth(o.Day), Orders),
            Best(o => SalesCalendar.StartOfMonth(o.Day), RevenueOf)
        );
    }
}
