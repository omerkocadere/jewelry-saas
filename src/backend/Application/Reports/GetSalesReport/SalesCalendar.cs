using KuyumSmart.Application.Reports.Common;

namespace KuyumSmart.Application.Reports.GetSalesReport;

/// <summary>
/// The daily half of the report's calendar: where today, this week and this month begin, how far
/// back the daily series reaches, and which day, week and month were the best on record.
/// </summary>
/// <remarks>
/// <para>Sibling of <see cref="SalesWindow"/>, split out for the same reason — the calendar rules are
/// the part worth testing on their own, while the handler around them is EF query plumbing.</para>
///
/// <para><b>UTC, like every other bucket in this report.</b> A tenant open 09:00-20:00 Istanbul trades
/// between 06:00 and 17:00 UTC, so its UTC and local calendar days are the same day. The monthly window
/// documents the same decision and the same refusal to patch it with a fixed offset.</para>
///
/// <para><b>UTC by the instant, never by the stamp.</b> These boundaries are compared against
/// <c>SoldAt</c> as instants, so the buckets beside them have to be counted as instants too — see
/// <c>MeasuredSale.MonthIndex</c>, and <c>SalesDayBoundaryTests</c>, which pins a sale stamped past a
/// local midnight to the UTC day it falls on.</para>
/// </remarks>
internal sealed class SalesCalendar
{
    /// <inheritdoc cref="ReportWindows.DailyDays"/>
    public const int DailyDays = ReportWindows.DailyDays;

    /// <summary>The window the hour-of-day rhythm is measured over. Reaches the client as <see cref="SalesReportDto.HourlyDays"/>.</summary>
    /// <remarks>Not in <see cref="ReportWindows"/>: nothing else measures against it.</remarks>
    public const int HourlyDays = 90;

    /// <param name="now">
    /// The instant the report is read at, UTC — now, or any instant of the day it is read as of. Only its
    /// date is used.
    /// </param>
    public SalesCalendar(DateTimeOffset now)
    {
        Today = DateOnly.FromDateTime(now.UtcDateTime);
        WeekStart = StartOfWeek(Today);
        MonthStart = StartOfMonth(Today);

        // Inclusive: a 400-day window ends today and opens 399 days earlier.
        DailyCutoff = Today.AddDays(-(DailyDays - 1));
        HourlyStart = Today.AddDays(-(HourlyDays - 1)).AtMidnightUtc();
    }

    /// <summary>
    /// The calendar a report is read on when its caller may name a day: that day's once the day has
    /// ended, and today's otherwise.
    /// </summary>
    /// <param name="asOf">The day asked for; <c>null</c> for now.</param>
    /// <remarks>
    /// <para><b>A day that has ended is read as of it:</b> it is this calendar's <see cref="Today"/>, the
    /// week and the month are the ones it fell in, and <see cref="ClosedAtUtc"/> stops every source at
    /// its last instant. <b>Today — and a day that has not come — is read live:</b> there is no "as of
    /// tomorrow", and today is still being written.</para>
    ///
    /// <para>Decided here, once, because the owner's page asks the sales report and the invoice line
    /// under it for the same day in one breath: decided in each, the two could open their three periods
    /// on different dates.</para>
    /// </remarks>
    public static SalesCalendar AsOf(DateOnly? asOf, TimeProvider clock) =>
        asOf is { } day && day < clock.GetUtcToday()
            ? new SalesCalendar(day.AtMidnightUtc()) { ClosedAtUtc = day.AtMidnightUtc().EndOfDayExclusive() }
            : new SalesCalendar(clock.GetUtcNow());

    /// <summary>
    /// The instant the day read as of ended — the exclusive upper bound on everything counted for it.
    /// <c>null</c> when the report is read live, which has none.
    /// </summary>
    /// <remarks>Only <see cref="AsOf"/> sets it: a calendar built for an instant is read live.</remarks>
    public DateTimeOffset? ClosedAtUtc { get; private init; }

    public DateOnly Today { get; }

    /// <summary>Monday of the current ISO week.</summary>
    public DateOnly WeekStart { get; }

    public DateOnly MonthStart { get; }

    /// <summary>Oldest day that survives onto the wire — see <see cref="SalesReportDto.Daily"/>.</summary>
    public DateOnly DailyCutoff { get; }

    /// <summary>The <c>SoldAt</c> cutoff for the hour-of-day aggregation.</summary>
    public DateTimeOffset HourlyStart { get; }

    /// <summary>Midnight UTC opening each pulse period — the <c>SoldAt</c> cutoffs the period query compares against.</summary>
    public DateTimeOffset DayStartUtc => Today.AtMidnightUtc();

    /// <inheritdoc cref="DayStartUtc"/>
    public DateTimeOffset WeekStartUtc => WeekStart.AtMidnightUtc();

    /// <inheritdoc cref="DayStartUtc"/>
    public DateTimeOffset MonthStartUtc => MonthStart.AtMidnightUtc();

    /// <summary>
    /// Where the period query's source has to open: the earliest of the three pulse periods.
    /// </summary>
    /// <remarks>
    /// The three periods are measured as conditional sums over one set of rows, so that set has to
    /// reach back to whichever of them opens first. That is the week in every month not beginning on
    /// a Monday — six months in seven — and cutting the source at the month instead silently drops
    /// the days this week covers in the last one. The conditional sums cannot count rows the source
    /// already excluded, so the week's breakdown would be a truncated total from the 1st
    /// until the first Monday, every month.
    /// </remarks>
    public DateTimeOffset PulseStartUtc => (WeekStart < MonthStart ? WeekStart : MonthStart).AtMidnightUtc();

    /// <summary>The same three boundaries, for the client to cut the daily series on — see <see cref="SalesPeriodStartsDto"/>.</summary>
    public SalesPeriodStartsDto PeriodStarts =>
        new()
        {
            Day = Today,
            Week = WeekStart,
            Month = MonthStart,
        };

    /// <summary>Monday of the week containing <paramref name="date"/>. ISO weeks, so Sunday closes a week rather than opening one.</summary>
    public static DateOnly StartOfWeek(DateOnly date) => date.AddDays(-(((int)date.DayOfWeek + 6) % 7));

    public static DateOnly StartOfMonth(DateOnly date) => new(date.Year, date.Month, 1);

    /// <summary>
    /// The best day, week and month on record, in each of the three metrics.
    /// </summary>
    /// <param name="days">
    /// Every day the tenant ever traded, sparse and in any order. The whole history rather than the
    /// windowed slice: "all-time" is the point, and the handler already holds this list to build the
    /// slice from, so the records cost a pass over memory instead of a second query.
    /// </param>
    /// <remarks>
    /// One set per metric because they genuinely disagree — the day that moved the most pieces is
    /// rarely the day that moved the most gold.
    ///
    /// <para>A record whose winning value is zero comes back <c>null</c>. An all-gold jeweler has no
    /// best silver day, and dating one would be worse than admitting there isn't one.</para>
    /// </remarks>
    public static SalesRecordsDto BuildRecords(IReadOnlyCollection<SalesDayDto> days)
    {
        // Bucketed once per grain rather than once per grain *and* metric: the three metrics read the
        // same nine sums, so grouping inside the per-metric pass did the whole roll-up three times
        // over to pick three different maxima out of it.
        var byDay = Bucket(days, static d => d);
        var byWeek = Bucket(days, StartOfWeek);
        var byMonth = Bucket(days, StartOfMonth);

        return new()
        {
            ByCount = BuildSet(static r => r.SaleCount),
            ByGold = BuildSet(static r => r.FineValueGoldGrams),
            BySilver = BuildSet(static r => r.FineValueSilverGrams),
        };

        SalesRecordSetDto BuildSet(Func<SalesRecordDto, decimal> metric) =>
            new()
            {
                Day = Best(byDay, metric),
                Week = Best(byWeek, metric),
                Month = Best(byMonth, metric),
            };
    }

    /// <summary>The sparse days summed into one candidate row per bucket, in no particular order.</summary>
    private static List<SalesRecordDto> Bucket(
        IReadOnlyCollection<SalesDayDto> days,
        Func<DateOnly, DateOnly> bucketStart
    ) =>
        [
            .. days.GroupBy(d => bucketStart(d.Date))
                .Select(bucket => new SalesRecordDto
                {
                    Start = bucket.Key,
                    SaleCount = bucket.Sum(d => d.SaleCount),
                    FineValueGoldGrams = FineTotal.Of(bucket.Sum(d => d.FineValueGoldGrams)),
                    FineValueSilverGrams = FineTotal.Of(bucket.Sum(d => d.FineValueSilverGrams)),
                }),
        ];

    private static SalesRecordDto? Best(List<SalesRecordDto> buckets, Func<SalesRecordDto, decimal> metric)
    {
        SalesRecordDto? best = null;
        var bestValue = 0m;

        foreach (var candidate in buckets)
        {
            var value = metric(candidate);

            // Nothing moved in this metric, so this bucket is not a record in it — an all-gold
            // jeweler leaves every silver record null rather than being handed an arbitrary date.
            if (value <= 0m)
                continue;

            // Ties break on the earlier date, explicitly rather than by falling out of iteration
            // order: a record is when you first got there, and that answer must not depend on how
            // the caller happened to sort its input.
            if (best is null || value > bestValue || (value == bestValue && candidate.Start < best.Start))
            {
                best = candidate;
                bestValue = value;
            }
        }

        return best;
    }
}
