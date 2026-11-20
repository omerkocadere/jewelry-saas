using KuyumSmart.Application.OrderTracking.Reports;
using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Tests.OrderTracking;

/// <summary>
/// The owner's Sipariş Takip report: every figure on it is defined by <see cref="OrderTrackingReportBuilder"/>, read off
/// the stored orders in tenant days (UTC+3).
/// </summary>
public class OrderTrackingReportBuilderTests
{
    private static readonly DateOnly Today = new(2026, 10, 26);

    /// <summary>Noon at the counter (UTC+3) on the given day.</summary>
    private static DateTimeOffset NoonOn(DateOnly day) => new(day.Year, day.Month, day.Day, 9, 0, 0, TimeSpan.Zero);

    private static ReportLine Line(
        decimal total = 1000m,
        int quantity = 1,
        int? productId = 1,
        string name = "Harf Kolye",
        string[]? platings = null,
        int? stageId = null,
        DateTimeOffset? stageSetAt = null,
        bool onDeletedStage = false
    ) => new(productId, name, null, quantity, total, platings ?? [], stageId, stageSetAt, onDeletedStage);

    private static int _nextId;

    private static ReportOrder Order(
        DateTimeOffset? orderedAt = null,
        OrderChannel channel = OrderChannel.Web,
        OrderKind kind = OrderKind.NewSale,
        TrackedOrderStatus status = TrackedOrderStatus.Open,
        decimal total = 1000m,
        OrderPaymentMethod? payment = OrderPaymentMethod.CashOnDelivery,
        OrderPaymentStatus? paymentStatus = null,
        DateOnly? shipAfter = null,
        DateTimeOffset? shippedAt = null,
        DateTimeOffset? cancelledAt = null,
        string city = "İstanbul",
        string customerKey = "naz|+905377778899",
        string customerName = "Naz Çalışkan",
        int? customerId = null,
        int customerOrderCount = 1,
        DateOnly? callBackOn = null,
        string? cancelReason = null,
        SystemCancelReason? cancelSystemReason = null,
        IReadOnlyList<ReportLine>? lines = null
    ) =>
        new(
            Interlocked.Increment(ref _nextId),
            channel,
            kind,
            status,
            orderedAt ?? NoonOn(Today),
            shipAfter,
            shippedAt,
            cancelledAt,
            null,
            total,
            payment,
            paymentStatus,
            city,
            customerKey,
            customerName,
            customerId,
            customerOrderCount,
            callBackOn,
            cancelReason,
            cancelSystemReason,
            lines ?? [Line(total)]
        );

    private static OrderTrackingReportDto Build(ReportWindow window, params ReportOrder[] orders) =>
        OrderTrackingReportBuilder.Build(new ReportInput(orders, [], [], null), window, Today);

    private static OrderTrackingReportDto Build(ReportInput input) =>
        OrderTrackingReportBuilder.Build(input, Last30(), Today);

    /// <summary>An order placed <paramref name="ago"/> days back and shipped <paramref name="days"/> days later.</summary>
    private static ReportOrder Shipped(int days, int ago = 40) =>
        Order(
            orderedAt: NoonOn(Today.AddDays(-ago)),
            status: TrackedOrderStatus.Shipped,
            shippedAt: NoonOn(Today.AddDays(-ago + days))
        );

    /// <summary>
    /// A delivered order from long ago, so the history is old enough that no shipment below falls in its first weeks —
    /// where only quick parcels can have been imported (<see cref="OrderTrackingReportBuilder.ShipHorizonDays"/>).
    /// </summary>
    private static ReportOrder Anchor() =>
        Order(orderedAt: NoonOn(Today.AddDays(-200)), status: TrackedOrderStatus.Delivered);

    /// <summary>Twenty orders shipped in 1 … 20 days, all within the last 90: their P90 is 18.</summary>
    private static IEnumerable<ReportOrder> TwentyShipped() =>
        Enumerable.Range(1, 20).Select(d => Shipped(d)).Prepend(Anchor());

    private static ReportWindow Last30() => ReportWindow.Resolve(ReportPeriod.Last30Days, Today, null, null);

    // ===== The window =====

    [Fact]
    public void Resolve_Last30Days_EndsToday_AndSpans30Days()
    {
        var window = ReportWindow.Resolve(ReportPeriod.Last30Days, Today, null, null);

        Assert.Equal(new ReportWindow(new DateOnly(2026, 9, 27), Today), window);
    }

    [Fact]
    public void Resolve_ThisWeek_StartsMonday()
    {
        var sunday = new DateOnly(2026, 10, 25);

        var window = ReportWindow.Resolve(ReportPeriod.ThisWeek, sunday, null, null);

        Assert.Equal(new ReportWindow(new DateOnly(2026, 10, 19), sunday), window);
    }

    [Fact]
    public void Resolve_TheOtherPresets_EndToday()
    {
        Assert.Equal(
            new ReportWindow(new DateOnly(2026, 10, 20), Today),
            ReportWindow.Resolve(ReportPeriod.Last7Days, Today, null, null)
        );
        Assert.Equal(
            new ReportWindow(new DateOnly(2026, 10, 1), Today),
            ReportWindow.Resolve(ReportPeriod.ThisMonth, Today, null, null)
        );
        Assert.Equal(
            new ReportWindow(new DateOnly(2026, 7, 27), Today),
            ReportWindow.Resolve(ReportPeriod.Last3Months, Today, null, null)
        );
        Assert.Equal(
            new ReportWindow(new DateOnly(2026, 1, 1), Today),
            ReportWindow.Resolve(ReportPeriod.ThisYear, Today, null, null)
        );
        Assert.Equal(
            new ReportWindow(new DateOnly(2026, 5, 1), new DateOnly(2026, 5, 31)),
            ReportWindow.Resolve(ReportPeriod.Custom, Today, new DateOnly(2026, 5, 1), new DateOnly(2026, 5, 31))
        );
    }

    [Fact]
    public void Previous_IsTheSameLength_EndingTheDayBefore()
    {
        var window = new ReportWindow(new DateOnly(2026, 9, 27), Today);

        Assert.Equal(new ReportWindow(new DateOnly(2026, 8, 28), new DateOnly(2026, 9, 26)), window.Previous());
    }

    [Fact]
    public void TheReport_NamesTheWindowsItComparesWith()
    {
        var report = Build(new ReportWindow(new DateOnly(2028, 2, 1), new DateOnly(2028, 2, 29)));

        Assert.Equal(new ReportWindowDto(new DateOnly(2028, 1, 3), new DateOnly(2028, 1, 31)), report.PreviousWindow);
        Assert.Equal(new ReportWindowDto(new DateOnly(2027, 2, 1), new DateOnly(2027, 2, 28)), report.LastYearWindow);
    }

    [Fact]
    public void YearAgo_MapsLeapDay_ToFebruary28()
    {
        var window = new ReportWindow(new DateOnly(2028, 2, 29), new DateOnly(2028, 3, 1));

        Assert.Equal(new ReportWindow(new DateOnly(2027, 2, 28), new DateOnly(2027, 3, 1)), window.YearAgo());
    }

    // ===== The period's figures =====

    [Fact]
    public void Revenue_SkipsCancelledAndReturned_AndCountsAResendOnItsOwnDay()
    {
        var report = Build(
            Last30(),
            Order(status: TrackedOrderStatus.Returned),
            Order(kind: OrderKind.ResendAfterReturn, payment: OrderPaymentMethod.BankTransfer),
            Order(status: TrackedOrderStatus.Cancelled, total: 500m)
        );

        Assert.Equal(1000m, report.Current.Revenue);
        Assert.Equal(1, report.Current.RevenueOrders);
        Assert.Equal(1, report.Current.Orders);
        Assert.Equal(2, report.Current.Placed);
        Assert.Equal(1, report.Current.Cancelled);
        Assert.Equal(1, report.Current.Returned);
        Assert.Equal(1, report.Current.Resends);
        Assert.Equal(0, report.Current.Repairs);
    }

    /// <summary>
    /// Why the cancelled sales were cancelled: the window's sales only — never a cancelled resend, one placed before the
    /// window, or one still standing — the most first, ties in Turkish alphabetical order, and always the figure's own
    /// cancelled count.
    /// </summary>
    [Fact]
    public void CancelReasons_CountTheWindowsCancelledSales_MostFirst_AndAddUpToTheCancelledFigure()
    {
        var before = NoonOn(Today.AddDays(-60));
        var report = Build(
            Last30(),
            Order(status: TrackedOrderStatus.Cancelled, cancelReason: "Ödeme gelmedi"),
            Order(status: TrackedOrderStatus.Cancelled, cancelReason: "Ödeme gelmedi"),
            Order(status: TrackedOrderStatus.Cancelled, cancelReason: "Müşteri vazgeçti"),
            Order(status: TrackedOrderStatus.Cancelled, cancelSystemReason: SystemCancelReason.ChannelCancelled),
            Order(status: TrackedOrderStatus.Cancelled, cancelReason: "Stokta yok", kind: OrderKind.ResendAfterReturn),
            Order(status: TrackedOrderStatus.Cancelled, cancelReason: "Stokta yok", orderedAt: before),
            Order()
        );

        Assert.Equal(
            [
                new ReportReasonDto("Ödeme gelmedi", 2),
                new ReportReasonDto("ikas'ta iptal edildi", 1),
                new ReportReasonDto("Müşteri vazgeçti", 1),
            ],
            report.CancelReasons
        );
        Assert.Equal(report.Current.Cancelled, report.CancelReasons.Sum(r => r.Orders));
    }

    /// <summary>
    /// A system reason carries no words of the tenant's: the report names it by the system's own, and an order cancelled
    /// before reasons were asked for — or one the read model gave neither — reads "Neden kaydedilmemiş".
    /// </summary>
    [Fact]
    public void CancelReasons_NameTheSystemsOwnByTheirWords()
    {
        var report = Build(
            Last30(),
            Order(status: TrackedOrderStatus.Cancelled, cancelSystemReason: SystemCancelReason.ChannelCancelled),
            Order(status: TrackedOrderStatus.Cancelled, cancelSystemReason: SystemCancelReason.Unrecorded),
            Order(status: TrackedOrderStatus.Cancelled, cancelSystemReason: SystemCancelReason.Unrecorded),
            Order(status: TrackedOrderStatus.Cancelled)
        );

        Assert.Equal(
            [
                new ReportReasonDto(TrackedOrder.UnrecordedCancelReason, 3),
                new ReportReasonDto(TrackedOrder.ChannelCancelReason, 1),
            ],
            report.CancelReasons
        );
    }

    [Fact]
    public void CancelReasons_AreEmpty_WhenNothingWasCancelled() =>
        Assert.Empty(Build(Last30(), Order()).CancelReasons);

    [Fact]
    public void Figures_SplitByChannel_AndCountPieces()
    {
        var report = Build(
            Last30(),
            Order(channel: OrderChannel.Web, lines: [Line(600m, 2), Line(400m)]),
            Order(channel: OrderChannel.WhatsApp, total: 300m)
        );

        Assert.Equal(1, report.Current.WebOrders);
        Assert.Equal(1, report.Current.WhatsAppOrders);
        Assert.Equal(1000m, report.Current.WebRevenue);
        Assert.Equal(300m, report.Current.WhatsAppRevenue);
        Assert.Equal(4, report.Current.Pieces);
    }

    [Fact]
    public void ThePreviousWindow_AndLastYear_AreFiguredApart()
    {
        var report = Build(
            Last30(),
            Order(),
            Order(orderedAt: NoonOn(new DateOnly(2026, 9, 1))),
            Order(orderedAt: NoonOn(new DateOnly(2026, 9, 2))),
            Order(orderedAt: NoonOn(new DateOnly(2025, 10, 10)))
        );

        Assert.Equal(1, report.Current.Orders);
        Assert.Equal(2, report.Previous.Orders);
        Assert.Equal(1, report.LastYear.Orders);
    }

    [Fact]
    public void AverageShipDays_IsTheMeanOfOrdersShippedInTheWindow()
    {
        var report = Build(
            Last30(),
            Anchor(),
            Order(
                orderedAt: NoonOn(new DateOnly(2026, 10, 1)),
                status: TrackedOrderStatus.Shipped,
                shippedAt: NoonOn(new DateOnly(2026, 10, 5))
            ),
            Order(
                orderedAt: NoonOn(new DateOnly(2026, 10, 1)),
                status: TrackedOrderStatus.Shipped,
                shippedAt: NoonOn(new DateOnly(2026, 10, 9))
            ),
            Order()
        );

        Assert.Equal(6d, report.Current.AverageShipDays);
        Assert.Null(report.Previous.AverageShipDays);
    }

    // ===== The day series =====

    [Fact]
    public void AnOrderAt2130Utc_IsTheNextTenantDay()
    {
        var report = Build(Last30(), Order(orderedAt: new DateTimeOffset(2026, 10, 25, 21, 30, 0, TimeSpan.Zero)));

        Assert.Equal(1, report.Days.Single(d => d.Day == Today).WebOrders);
        Assert.Equal(0, report.Days.Single(d => d.Day == Today.AddDays(-1)).WebOrders);
    }

    [Fact]
    public void Days_CoverEveryDayOfTheWindow_WithLastYearAligned()
    {
        var window = new ReportWindow(new DateOnly(2026, 10, 24), Today);

        var report = Build(
            window,
            Order(orderedAt: NoonOn(new DateOnly(2026, 10, 25)), channel: OrderChannel.WhatsApp, total: 250m),
            Order(orderedAt: NoonOn(new DateOnly(2025, 10, 25)), total: 900m)
        );

        Assert.Equal([new DateOnly(2026, 10, 24), new DateOnly(2026, 10, 25), Today], report.Days.Select(d => d.Day));
        var day = report.Days[1];
        Assert.Equal(1, day.WhatsAppOrders);
        Assert.Equal(250m, day.Revenue);
        Assert.Equal(1, day.LastYearOrders);
        Assert.Equal(900m, day.LastYearRevenue);
    }

    // ===== Payments =====

    [Fact]
    public void Payments_GroupByMethod_NullIncluded()
    {
        var report = Build(
            Last30(),
            Order(payment: OrderPaymentMethod.CashOnDelivery),
            Order(payment: OrderPaymentMethod.CashOnDelivery, status: TrackedOrderStatus.Cancelled),
            Order(payment: null, total: 400m)
        );

        var cash = report.Payments.Single(p => p.Method == OrderPaymentMethod.CashOnDelivery);
        Assert.Equal(1, cash.Orders);
        Assert.Equal(1, cash.Cancelled);
        Assert.Equal(1000m, cash.Revenue);
        var none = report.Payments.Single(p => p.Method is null);
        Assert.Equal(1, none.Orders);
        Assert.Equal(400m, none.Revenue);
    }

    // ===== Now =====

    [Fact]
    public void NormalDays_IsTheP90OfTheLast90Days()
    {
        var report = Build(Last30(), [.. TwentyShipped()]);

        Assert.Equal(18, report.Now.NormalDays);
    }

    [Fact]
    public void NormalDays_LeavesOutOrdersShippedMoreThan90DaysAgo()
    {
        var report = Build(Last30(), [.. TwentyShipped(), Shipped(1, ago: 120)]);

        Assert.Equal(18, report.Now.NormalDays);
    }

    [Fact]
    public void NormalDays_IsNull_Below20ShippedOrders()
    {
        var report = Build(
            Last30(),
            [Anchor(), .. Enumerable.Range(1, 19).Select(d => Shipped(d)), Order(orderedAt: NoonOn(Today.AddDays(-60)))]
        );

        Assert.Null(report.Now.NormalDays);
        Assert.Equal(0, report.Now.LongWaiting);
    }

    [Fact]
    public void LongWaiting_CountsOpenOrdersPastNormal()
    {
        var report = Build(
            Last30(),
            [
                .. TwentyShipped(),
                Order(orderedAt: NoonOn(Today.AddDays(-18))),
                Order(orderedAt: NoonOn(Today.AddDays(-19)), kind: OrderKind.Repair),
            ]
        );

        Assert.Equal(1, report.Now.LongWaiting);
        Assert.Equal(2, report.Now.Waiting);
        Assert.Equal(19, report.Now.OldestWaitingDays);
        Assert.Equal([new ReportCountDto(18, 1), new ReportCountDto(19, 1)], report.Now.WaitingByDays);
    }

    [Fact]
    public void Today_CountsTodaysNewSales_ByChannel()
    {
        var report = Build(
            Last30(),
            Order(),
            Order(channel: OrderChannel.WhatsApp),
            Order(status: TrackedOrderStatus.Cancelled),
            Order(orderedAt: NoonOn(Today.AddDays(-1)))
        );

        Assert.Equal(1, report.Now.TodayWeb);
        Assert.Equal(1, report.Now.TodayWhatsApp);
    }

    [Fact]
    public void CallsDue_AreOpenOrdersWhoseCallBackDayHasCome()
    {
        var report = Build(
            Last30(),
            Order(callBackOn: Today),
            Order(callBackOn: Today.AddDays(-2)),
            Order(callBackOn: Today.AddDays(1)),
            Order(callBackOn: Today, status: TrackedOrderStatus.Shipped, shippedAt: NoonOn(Today))
        );

        Assert.Equal(2, report.Now.CallsDue);
    }

    [Fact]
    public void AwaitingPayments_SkipCancelledAndWebOrders()
    {
        var report = Build(
            Last30(),
            Order(channel: OrderChannel.WhatsApp, paymentStatus: OrderPaymentStatus.Awaiting, total: 700m),
            Order(
                channel: OrderChannel.WhatsApp,
                paymentStatus: OrderPaymentStatus.Awaiting,
                status: TrackedOrderStatus.Cancelled
            ),
            Order(channel: OrderChannel.WhatsApp, paymentStatus: OrderPaymentStatus.Received),
            Order(channel: OrderChannel.Web, paymentStatus: OrderPaymentStatus.Awaiting)
        );

        Assert.Equal(1, report.Now.AwaitingPayments);
        Assert.Equal(700m, report.Now.AwaitingAmount);
    }

    [Fact]
    public void Stages_ListEveryStage_InTurkishOrder_AndTheUnstagedLast()
    {
        var report = Build(
            new ReportInput(
                [
                    Order(lines: [Line(quantity: 2), Line(stageId: 2, stageSetAt: NoonOn(Today.AddDays(-3)))]),
                    Order(lines: [Line(stageId: 2, stageSetAt: NoonOn(Today.AddDays(-1)))]),
                    Order(status: TrackedOrderStatus.Shipped, shippedAt: NoonOn(Today), lines: [Line(stageId: 1)]),
                ],
                [],
                [new ReportStage(1, "Sevke hazır"), new ReportStage(2, "Cila"), new ReportStage(3, "Çizim")],
                null
            )
        );

        Assert.Equal(
            [
                new ReportStageDto(2, "Cila", 2, 3),
                new ReportStageDto(3, "Çizim", 0, null),
                new ReportStageDto(1, "Sevke hazır", 0, null),
                new ReportStageDto(null, null, 2, null),
            ],
            report.Now.Stages
        );
    }

    /// <summary>A piece whose stage was deleted is over with it: counted in no row, not even the unstaged one.</summary>
    [Fact]
    public void Stages_CountAPieceOnADeletedStage_InNoRow()
    {
        var report = Build(
            new ReportInput(
                [Order(lines: [Line(onDeletedStage: true), Line()])],
                [],
                [new ReportStage(1, "Cila")],
                null
            )
        );

        // Fails if: the "aşamasız" row still sums every line with no StageId.
        Assert.Equal(
            [new ReportStageDto(1, "Cila", 0, null), new ReportStageDto(null, null, 1, null)],
            report.Now.Stages
        );
    }

    // ===== Shipping =====

    [Fact]
    public void ShipTime_CountsFromTheShipAfterDay()
    {
        var report = Build(
            Last30(),
            Anchor(),
            Order(
                orderedAt: NoonOn(new DateOnly(2026, 10, 1)),
                shipAfter: new DateOnly(2026, 10, 5),
                status: TrackedOrderStatus.Shipped,
                shippedAt: NoonOn(new DateOnly(2026, 10, 8))
            )
        );

        Assert.Equal([new ReportCountDto(3, 1)], report.Shipping.Distribution);
    }

    [Fact]
    public void Median_IsTheLowerMiddle_AndP90TheNearestRank()
    {
        var report = Build(Last30(), Anchor(), Shipped(2, 20), Shipped(4, 20), Shipped(6, 20), Shipped(8, 20));

        Assert.Equal(4, report.Shipping.MedianDays);
        Assert.Equal(8, report.Shipping.P90Days);
    }

    [Fact]
    public void Shipping_ReadsOnlyOrdersShippedInTheWindow()
    {
        var report = Build(Last30(), Anchor(), Shipped(3, 20), Shipped(3, 100));

        Assert.Equal([new ReportCountDto(3, 1)], report.Shipping.Distribution);
    }

    [Fact]
    public void ShipWeeks_GroupByTheMondayOfTheShipDay_OverAllHistory()
    {
        var report = Build(
            Last30(),
            Order(orderedAt: NoonOn(new DateOnly(2026, 6, 1)), status: TrackedOrderStatus.Delivered),
            Order(
                orderedAt: NoonOn(new DateOnly(2026, 8, 3)),
                status: TrackedOrderStatus.Shipped,
                shippedAt: NoonOn(new DateOnly(2026, 8, 9))
            ),
            Order(
                orderedAt: NoonOn(new DateOnly(2026, 8, 6)),
                status: TrackedOrderStatus.Delivered,
                shippedAt: NoonOn(new DateOnly(2026, 8, 8))
            ),
            Order(
                orderedAt: NoonOn(new DateOnly(2026, 8, 10)),
                status: TrackedOrderStatus.Shipped,
                shippedAt: NoonOn(new DateOnly(2026, 8, 20))
            )
        );

        Assert.Equal(
            [
                new ReportShipWeekDto(new DateOnly(2026, 8, 3), 2, 2, 6),
                new ReportShipWeekDto(new DateOnly(2026, 8, 17), 1, 10, 10),
            ],
            report.Shipping.Weeks
        );
    }

    // ===== When orders come =====

    [Fact]
    public void Hours_UseTheTenantClock()
    {
        var report = Build(Last30(), Order(orderedAt: new DateTimeOffset(2026, 10, 20, 19, 15, 0, TimeSpan.Zero)));

        Assert.Equal([new ReportHourDto(OrderChannel.Web, 2, 22, 1)], report.Hours);
    }

    [Fact]
    public void Hours_CountEveryOrderPlaced_ByChannel()
    {
        var at = new DateTimeOffset(2026, 10, 21, 12, 0, 0, TimeSpan.Zero);

        var report = Build(
            Last30(),
            Order(orderedAt: at),
            Order(orderedAt: at, status: TrackedOrderStatus.Cancelled),
            Order(orderedAt: at, channel: OrderChannel.WhatsApp)
        );

        Assert.Equal(
            [new ReportHourDto(OrderChannel.WhatsApp, 3, 15, 1), new ReportHourDto(OrderChannel.Web, 3, 15, 2)],
            report.Hours.OrderBy(h => h.Channel)
        );
    }

    [Fact]
    public void Calendar_Spans364DaysEndingToday()
    {
        var report = Build(
            Last30(),
            Order(),
            Order(),
            Order(orderedAt: NoonOn(Today.AddDays(-363))),
            Order(orderedAt: NoonOn(Today.AddDays(-364)))
        );

        Assert.Equal(
            [new ReportCalendarDayDto(Today.AddDays(-363), 1), new ReportCalendarDayDto(Today, 2)],
            report.Calendar
        );
    }

    // ===== Products =====

    private static readonly ReportCatalogProduct Kolye = new(
        1,
        "Aile Kolyesi",
        "img-1",
        "Kolye",
        CatalogFulfilment.Drawing,
        ["Aile", "Harf"]
    );

    private static readonly ReportCatalogProduct Tasma = new(2, "Tasma", null, "Tasma", CatalogFulfilment.Stock, []);

    private static OrderTrackingReportDto BuildWithCatalog(params ReportOrder[] orders) =>
        Build(new ReportInput(orders, [Kolye, Tasma], [], "m-1"));

    [Fact]
    public void Products_AreTheCataloguesNames_WithTheirPiecesAndRevenue()
    {
        var report = BuildWithCatalog(
            Order(lines: [Line(1200m, 2, productId: 1, name: "Aile Kolyesi ( 3 harfli )")]),
            Order(lines: [Line(500m, 1, productId: 2)]),
            Order(status: TrackedOrderStatus.Returned, lines: [Line(600m, 1, productId: 1)])
        );

        var kolye = report.Products[0];
        Assert.Equal("Aile Kolyesi", kolye.Name);
        Assert.Equal(1, kolye.CatalogProductId);
        Assert.Equal("Kolye", kolye.Kind);
        Assert.Equal(3, kolye.Pieces);
        Assert.Equal(1200m, kolye.Revenue);
        Assert.Equal(1, kolye.CancelledOrReturned);
        Assert.Equal("https://cdn.myikas.com/images/m-1/img-1/image_180.webp", kolye.ImageUrl);
        Assert.Equal("Tasma", report.Products[1].Name);
    }

    [Fact]
    public void AnUncataloguedLine_IsItsOwnProduct()
    {
        var report = BuildWithCatalog(Order(lines: [Line(productId: null, name: "Eski Yüzük")]));

        var product = Assert.Single(report.Products);
        Assert.Null(product.CatalogProductId);
        Assert.Equal("Eski Yüzük", product.Name);
        Assert.Null(product.Kind);
    }

    [Fact]
    public void AProductInTwoGroups_CountsInBoth()
    {
        var report = BuildWithCatalog(
            Order(lines: [Line(quantity: 2, productId: 1)]),
            Order(lines: [Line(productId: 2)])
        );

        Assert.Equal(
            [new ReportShareDto("Aile", 2), new ReportShareDto("Harf", 2), new ReportShareDto(null, 1)],
            report.Groups
        );
        Assert.Equal([new ReportShareDto("Kolye", 2), new ReportShareDto("Tasma", 1)], report.Kinds);
        Assert.Equal([new ReportShareDto("Drawing", 2), new ReportShareDto("Stock", 1)], report.Fulfilment);
    }

    [Fact]
    public void Plating_CountsPieces_TheUnsetIncluded()
    {
        var report = BuildWithCatalog(
            Order(lines: [Line(quantity: 2, platings: ["GOLD"]), Line()]),
            Order(status: TrackedOrderStatus.Cancelled, lines: [Line(platings: ["GOLD"])])
        );

        Assert.Equal([new ReportShareDto("GOLD", 2), new ReportShareDto(null, 1)], report.Plating);
    }

    /// <summary>GOLD on the chain and GOLD on the charm is one plating of the piece: counted once, not per option.</summary>
    [Fact]
    public void ThePlatingTwoOptionsShare_CountsThePieceOnce()
    {
        var report = BuildWithCatalog(Order(lines: [Line(quantity: 2, platings: ["GOLD", "GOLD", "ROSE"])]));

        Assert.Equal([new ReportShareDto("GOLD", 2), new ReportShareDto("ROSE", 2)], report.Plating);
    }

    [Fact]
    public void APieceWithTwoPlatings_CountsUnderBoth_AndOneWithNoneUnderTheUnset()
    {
        var report = BuildWithCatalog(
            Order(lines: [Line(quantity: 2, platings: ["GOLD", "ROSE"]), Line(platings: ["ROSE"]), Line()])
        );

        Assert.Equal(
            [new ReportShareDto("ROSE", 3), new ReportShareDto("GOLD", 2), new ReportShareDto(null, 1)],
            report.Plating
        );
    }

    // ===== Customers and places =====

    [Fact]
    public void Cities_CountOrders_AndTheirRevenue()
    {
        var report = Build(
            Last30(),
            Order(city: "Ankara"),
            Order(city: "Ankara", status: TrackedOrderStatus.Returned),
            Order(city: "İzmir", total: 300m)
        );

        Assert.Equal([new ReportCityDto("Ankara", 2, 1000m), new ReportCityDto("İzmir", 1, 300m)], report.Cities);
    }

    [Fact]
    public void NewAndReturning_FollowTheCustomersOrderCount()
    {
        var report = Build(
            Last30(),
            Order(customerOrderCount: 1),
            Order(customerOrderCount: 3),
            Order(customerOrderCount: 2)
        );

        Assert.Equal(1, report.Customers.NewOrders);
        Assert.Equal(2, report.Customers.ReturningOrders);
    }

    [Fact]
    public void TopCustomers_AreTenAtMost_ByOrders_NamedByTheirLatestOrder()
    {
        var orders = Enumerable
            .Range(1, 12)
            .Select(i => Order(customerKey: $"k{i}", customerName: $"Müşteri {i}"))
            .Concat([
                Order(customerKey: "k5", customerName: "eski ad", orderedAt: NoonOn(Today.AddDays(-2))),
                Order(
                    customerKey: "k5",
                    customerName: "Ayşe Yılmaz",
                    channel: OrderChannel.WhatsApp,
                    customerId: 9,
                    orderedAt: new DateTimeOffset(2026, 10, 26, 15, 0, 0, TimeSpan.Zero)
                ),
            ])
            .ToArray();

        var report = Build(Last30(), orders);

        Assert.Equal(10, report.Customers.Top.Count);
        var top = report.Customers.Top[0];
        Assert.Equal(new ReportCustomerDto("k5", "Ayşe Yılmaz", OrderChannel.WhatsApp, 9, 3, 3000m), top);
    }

    // ===== Records =====

    [Fact]
    public void Records_PickTheBestDayWeekAndMonth_OverAllHistory()
    {
        var report = Build(
            Last30(),
            Order(orderedAt: NoonOn(new DateOnly(2026, 8, 4)), total: 5000m),
            Order(orderedAt: NoonOn(new DateOnly(2026, 8, 5))),
            Order(orderedAt: NoonOn(new DateOnly(2026, 8, 5))),
            Order(orderedAt: NoonOn(new DateOnly(2026, 9, 14))),
            Order(orderedAt: NoonOn(new DateOnly(2026, 9, 15))),
            Order(orderedAt: NoonOn(new DateOnly(2026, 9, 16)))
        );

        Assert.Equal(new ReportRecordDto(new DateOnly(2026, 8, 5), 2), report.Records.DayByOrders);
        Assert.Equal(new ReportRecordDto(new DateOnly(2026, 8, 4), 5000m), report.Records.DayByRevenue);
        Assert.Equal(new ReportRecordDto(new DateOnly(2026, 8, 3), 3), report.Records.WeekByOrders);
        Assert.Equal(new ReportRecordDto(new DateOnly(2026, 8, 3), 7000m), report.Records.WeekByRevenue);
        Assert.Equal(new ReportRecordDto(new DateOnly(2026, 8, 1), 3), report.Records.MonthByOrders);
        Assert.Equal(new ReportRecordDto(new DateOnly(2026, 8, 1), 7000m), report.Records.MonthByRevenue);
    }

    /// <summary>
    /// The import holds orders from its first day on, so a parcel shipped in the history's first weeks is there only if it
    /// was quick: counting those weeks would make the tenant look fast at the start and slower after.
    /// </summary>
    [Fact]
    public void ShipTimes_LeaveOutTheHistorysFirstThreeWeeks()
    {
        var report = Build(
            Last30(),
            Order(
                orderedAt: NoonOn(new DateOnly(2026, 10, 1)),
                status: TrackedOrderStatus.Shipped,
                shippedAt: NoonOn(new DateOnly(2026, 10, 5))
            ),
            Order(
                orderedAt: NoonOn(new DateOnly(2026, 10, 8)),
                status: TrackedOrderStatus.Shipped,
                shippedAt: NoonOn(new DateOnly(2026, 10, 22))
            )
        );

        Assert.Equal([new ReportCountDto(14, 1)], report.Shipping.Distribution);
        Assert.Equal(14d, report.Current.AverageShipDays);
        Assert.Equal([new DateOnly(2026, 10, 19)], report.Shipping.Weeks.Select(w => w.WeekStart));
    }

    /// <summary>A refusal at the door shows only after the parcel reached it: the loss rate is out of the settled.</summary>
    [Fact]
    public void Payments_CountTheSettled_TheOrdersWhoseOutcomeIsKnown()
    {
        var report = Build(
            Last30(),
            Order(status: TrackedOrderStatus.Delivered, shippedAt: NoonOn(Today)),
            Order(status: TrackedOrderStatus.Returned, shippedAt: NoonOn(Today)),
            Order(status: TrackedOrderStatus.Cancelled),
            Order(status: TrackedOrderStatus.Shipped, shippedAt: NoonOn(Today)),
            Order(),
            Order(kind: OrderKind.ResendAfterReturn, status: TrackedOrderStatus.Delivered)
        );

        var cash = Assert.Single(report.Payments);
        Assert.Equal(3, cash.Settled);
    }

    /// <summary>A 29 February has no day a year back, and the 28th after a leap year carries the 29th too.</summary>
    [Fact]
    public void LastYear_OfALeapDay_IsNothing_AndThe28thAfterOneTakesIt()
    {
        var leap = Build(
            new ReportWindow(new DateOnly(2028, 2, 28), new DateOnly(2028, 2, 29)),
            Order(orderedAt: NoonOn(new DateOnly(2027, 2, 28)))
        );
        var after = Build(
            new ReportWindow(new DateOnly(2029, 2, 28), new DateOnly(2029, 3, 1)),
            Order(orderedAt: NoonOn(new DateOnly(2028, 2, 28))),
            Order(orderedAt: NoonOn(new DateOnly(2028, 2, 29)))
        );

        Assert.Equal([1, 0], leap.Days.Select(d => d.LastYearOrders));
        Assert.Equal([2, 0], after.Days.Select(d => d.LastYearOrders));
    }

    // ===== An empty tenant =====

    [Fact]
    public void Build_WithNoOrders_ReturnsZerosAndNoFirstDay()
    {
        var report = Build(Last30());

        Assert.Equal(0, report.Current.Orders);
        Assert.Null(report.Current.AverageShipDays);
        Assert.Null(report.FirstOrderDay);
        Assert.Equal(30, report.Days.Count);
        Assert.Empty(report.Payments);
        Assert.Equal(Today, report.Today);
        Assert.Null(report.Now.NormalDays);
        Assert.Null(report.Now.OldestWaitingDays);
        Assert.Empty(report.Now.Stages);
        Assert.Null(report.Shipping.MedianDays);
        Assert.Empty(report.Shipping.Weeks);
        Assert.Empty(report.Hours);
        Assert.Empty(report.Products);
        Assert.Empty(report.Customers.Top);
        Assert.Null(report.Records.DayByOrders);
        Assert.Null(report.Records.MonthByRevenue);
    }

    [Fact]
    public void FirstOrderDay_IsTheEarliestStoredOrdersTenantDay()
    {
        var report = Build(
            Last30(),
            Order(),
            Order(orderedAt: new DateTimeOffset(2026, 9, 22, 22, 38, 0, TimeSpan.Zero))
        );

        Assert.Equal(new DateOnly(2026, 9, 23), report.FirstOrderDay);
    }
}
