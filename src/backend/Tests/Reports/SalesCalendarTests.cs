using System.Globalization;
using KuyumSmart.Application.Reports.Common;
using KuyumSmart.Application.Reports.GetSalesReport;
using KuyumSmart.Tests.TestSupport;

namespace KuyumSmart.Tests.Reports;

/// <summary>
/// Covers the sales report's daily calendar and its all-time records. Sibling of
/// <see cref="SalesWindowTests"/>: the handler around this is EF query plumbing that only a database
/// can exercise, so everything with a rule worth breaking lives here.
/// </summary>
public class SalesCalendarTests
{
    /// <summary>A Thursday, so week arithmetic has to move backwards to reach Monday.</summary>
    private static readonly DateTimeOffset Thursday = new(2026, 8, 13, 13, 45, 0, TimeSpan.Zero);

    private static SalesDayDto Day(string date, int count = 1, decimal gold = 0m, decimal silver = 0m) =>
        new()
        {
            Date = DateOnly.Parse(date, CultureInfo.InvariantCulture),
            SaleCount = count,
            FineValueGoldGrams = gold,
            FineValueSilverGrams = silver,
        };

    // ============================================================
    // Calendar
    // ============================================================

    [Theory]
    // Every day of one ISO week folds back to the same Monday, Sunday included.
    [InlineData("2026-08-10", "2026-08-10")] // Monday
    [InlineData("2026-08-11", "2026-08-10")] // Tuesday
    [InlineData("2026-08-13", "2026-08-10")] // Thursday
    [InlineData("2026-08-16", "2026-08-10")] // Sunday — closes the week, does not open one
    [InlineData("2026-08-17", "2026-08-17")] // next Monday
    public void StartOfWeek_FoldsToMonday(string date, string expected)
    {
        var actual = SalesCalendar.StartOfWeek(DateOnly.Parse(date, CultureInfo.InvariantCulture));

        Assert.Equal(DateOnly.Parse(expected, CultureInfo.InvariantCulture), actual);
    }

    [Fact]
    public void StartOfWeek_CrossesTheMonthAndYearBoundary()
    {
        // 2026-01-01 is a Thursday, so its week opened in the previous December.
        Assert.Equal(new DateOnly(2025, 12, 29), SalesCalendar.StartOfWeek(new DateOnly(2026, 1, 1)));
    }

    [Fact]
    public void PeriodStarts_AreTodayThisMondayAndTheFirstOfTheMonth()
    {
        var starts = new SalesCalendar(Thursday).PeriodStarts;

        Assert.Equal(new DateOnly(2026, 8, 13), starts.Day);
        Assert.Equal(new DateOnly(2026, 8, 10), starts.Week);
        Assert.Equal(new DateOnly(2026, 8, 1), starts.Month);
    }

    [Fact]
    public void PulseStart_OpensAtTheWeekWhenItReachesIntoTheMonthBefore()
    {
        // 2026-09-02 is a Wednesday; its week opened Monday 2026-08-31, in August. Cutting the period
        // source at September 1st would hide the 31st from a week that covers it, and the conditional
        // week sums cannot count rows the source dropped.
        var calendar = new SalesCalendar(new DateTimeOffset(2026, 9, 2, 9, 0, 0, TimeSpan.Zero));

        Assert.Equal(new DateOnly(2026, 8, 31), DateOnly.FromDateTime(calendar.PulseStartUtc.UtcDateTime));
        Assert.True(calendar.PulseStartUtc < calendar.MonthStartUtc);
    }

    [Fact]
    public void PulseStart_OpensAtTheMonthOnceTheWeekNoLongerPrecedesIt()
    {
        // Same month, past the first Monday: the week now opens inside September, so the month is the
        // earlier of the two and the source needs nothing extra.
        var calendar = new SalesCalendar(Thursday);

        Assert.Equal(calendar.MonthStartUtc, calendar.PulseStartUtc);
    }

    [Fact]
    public void PulseStart_NeverOpensAfterEitherPeriodItFeeds()
    {
        // The invariant the period query relies on, walked across a year: whichever period opens
        // first, the shared source opens no later than it.
        for (var day = new DateOnly(2026, 1, 1); day.Year == 2026; day = day.AddDays(1))
        {
            var calendar = new SalesCalendar(new DateTimeOffset(day.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero));

            Assert.True(calendar.PulseStartUtc <= calendar.WeekStartUtc, $"week regressed on {day}");
            Assert.True(calendar.PulseStartUtc <= calendar.MonthStartUtc, $"month regressed on {day}");
        }
    }

    [Fact]
    public void PeriodStartsUtc_AreMidnight_NotTheCurrentTimeOfDay()
    {
        // The period query compares SoldAt against these. Carrying 13:45 would drop every sale made
        // this morning out of "today" — and out of it only, so the card would disagree with the
        // daily series the client cuts on the DateOnly beside it.
        var calendar = new SalesCalendar(Thursday);

        Assert.Equal(new DateTimeOffset(2026, 8, 13, 0, 0, 0, TimeSpan.Zero), calendar.DayStartUtc);
        Assert.Equal(new DateTimeOffset(2026, 8, 10, 0, 0, 0, TimeSpan.Zero), calendar.WeekStartUtc);
        Assert.Equal(new DateTimeOffset(2026, 8, 1, 0, 0, 0, TimeSpan.Zero), calendar.MonthStartUtc);
    }

    [Fact]
    public void AsOf_ADayThatHasEnded_IsThatDaysCalendar_AndStopsAtItsLastInstant()
    {
        // Tuesday, read on the Thursday after: Tuesday is the report's today, and nothing from
        // Wednesday on is in it.
        var calendar = SalesCalendar.AsOf(new DateOnly(2026, 8, 11), new FixedTimeProvider(Thursday));

        Assert.Equal(new DateOnly(2026, 8, 11), calendar.Today);
        Assert.Equal(new DateOnly(2026, 8, 10), calendar.WeekStart);
        Assert.Equal(new DateTimeOffset(2026, 8, 12, 0, 0, 0, TimeSpan.Zero), calendar.ClosedAtUtc);
    }

    [Theory]
    [InlineData(null)] // no day asked for
    [InlineData("2026-08-13")] // today — still being written
    [InlineData("2026-08-14")] // tomorrow — there is no "as of tomorrow"
    public void AsOf_NoDay_Today_OrADayToCome_IsReadLive(string? asOf)
    {
        var day = asOf is null ? (DateOnly?)null : DateOnly.Parse(asOf, CultureInfo.InvariantCulture);

        var calendar = SalesCalendar.AsOf(day, new FixedTimeProvider(Thursday));

        Assert.Equal(new DateOnly(2026, 8, 13), calendar.Today);
        Assert.Null(calendar.ClosedAtUtc);
    }

    [Fact]
    public void DailyCutoff_IsInclusive_SoTheWindowIsExactlyDailyDaysLong()
    {
        var calendar = new SalesCalendar(Thursday);

        Assert.Equal(SalesCalendar.DailyDays - 1, calendar.Today.DayNumber - calendar.DailyCutoff.DayNumber);
    }

    [Fact]
    public void HourlyStart_IsMidnight_SoTheOldestDayIsWholeRatherThanPartial()
    {
        var calendar = new SalesCalendar(Thursday);

        Assert.Equal(TimeSpan.Zero, calendar.HourlyStart.TimeOfDay);
        Assert.Equal(
            SalesCalendar.HourlyDays - 1,
            calendar.Today.DayNumber - DateOnly.FromDateTime(calendar.HourlyStart.UtcDateTime).DayNumber
        );
    }

    // ============================================================
    // Records
    // ============================================================

    [Fact]
    public void BuildRecords_PicksTheBestDayWeekAndMonth()
    {
        // Two weeks: the 10th-16th is one ISO week, the 3rd-9th the one before.
        SalesDayDto[] days =
        [
            Day("2026-07-06", count: 20),
            Day("2026-08-04", count: 9),
            Day("2026-08-05", count: 9),
            Day("2026-08-11", count: 15),
            Day("2026-08-12", count: 8),
        ];

        var records = SalesCalendar.BuildRecords(days).ByCount;

        // The three grains genuinely disagree here, which is the point: the best single day belongs
        // to July, the best week and the best month to August.
        Assert.Equal(new DateOnly(2026, 7, 6), records.Day!.Start);
        Assert.Equal(20, records.Day.SaleCount);

        // 23 across the 10th-16th, against 18 across the 3rd-9th and 20 in July's week.
        Assert.Equal(new DateOnly(2026, 8, 10), records.Week!.Start);
        Assert.Equal(23, records.Week.SaleCount);

        // August totals 41 against July's 20.
        Assert.Equal(new DateOnly(2026, 8, 1), records.Month!.Start);
        Assert.Equal(41, records.Month.SaleCount);
    }

    [Fact]
    public void BuildRecords_DisagreeBetweenMetrics()
    {
        // The whole reason there is one record set per metric: a busy day of light pieces and a quiet
        // day of heavy ones are different records, and calling either one "best" is wrong for the
        // other selector.
        SalesDayDto[] days = [Day("2026-08-11", count: 30, gold: 12m), Day("2026-08-12", count: 3, gold: 90m)];

        var records = SalesCalendar.BuildRecords(days);

        Assert.Equal(new DateOnly(2026, 8, 11), records.ByCount.Day!.Start);
        Assert.Equal(new DateOnly(2026, 8, 12), records.ByGold.Day!.Start);
    }

    [Fact]
    public void BuildRecords_CarriesEveryMeasureOnTheWinner_NotJustTheOneItWonOn()
    {
        SalesDayDto[] days = [Day("2026-08-11", count: 4, gold: 42.5m, silver: 3m)];

        var day = SalesCalendar.BuildRecords(days).ByCount.Day!;

        Assert.Equal(4, day.SaleCount);
        Assert.Equal(42.5m, day.FineValueGoldGrams);
        Assert.Equal(3m, day.FineValueSilverGrams);
    }

    [Fact]
    public void BuildRecords_ReturnsNullForAMetricThatNeverMoved()
    {
        // An all-gold jeweler has no best silver day. Dating one would be worse than admitting there
        // isn't one — every tenant in the test data is exactly this shape.
        SalesDayDto[] days = [Day("2026-08-11", count: 4, gold: 42.5m), Day("2026-08-12", count: 2, gold: 10m)];

        var records = SalesCalendar.BuildRecords(days);

        Assert.NotNull(records.ByGold.Day);
        Assert.Null(records.BySilver.Day);
        Assert.Null(records.BySilver.Week);
        Assert.Null(records.BySilver.Month);
    }

    [Fact]
    public void BuildRecords_OnAnEmptyHistory_IsAllNulls()
    {
        var records = SalesCalendar.BuildRecords([]);

        Assert.Null(records.ByCount.Day);
        Assert.Null(records.ByCount.Week);
        Assert.Null(records.ByCount.Month);
    }

    [Fact]
    public void BuildRecords_OnATie_KeepsTheEarlierDate()
    {
        // A record is when you first got there, not the last time you matched it.
        SalesDayDto[] days = [Day("2026-08-12", count: 7), Day("2026-08-04", count: 7)];

        Assert.Equal(new DateOnly(2026, 8, 4), SalesCalendar.BuildRecords(days).ByCount.Day!.Start);
    }

    [Fact]
    public void BuildRecords_WeeksSpanTheMonthBoundary()
    {
        // 2026-01-31 is a Saturday, so it shares an ISO week with 2026-02-01's Sunday. A week record
        // that reset at the month boundary would report two half-weeks instead of the real one.
        SalesDayDto[] days = [Day("2026-01-31", count: 6), Day("2026-02-01", count: 5)];

        var week = SalesCalendar.BuildRecords(days).ByCount.Week!;

        Assert.Equal(new DateOnly(2026, 1, 26), week.Start);
        Assert.Equal(11, week.SaleCount);
    }

    [Fact]
    public void BuildRecords_AcceptsDaysInAnyOrder()
    {
        SalesDayDto[] days = [Day("2026-08-12", count: 4), Day("2026-08-04", count: 9), Day("2026-08-11", count: 2)];

        Assert.Equal(new DateOnly(2026, 8, 4), SalesCalendar.BuildRecords(days).ByCount.Day!.Start);
    }
}
