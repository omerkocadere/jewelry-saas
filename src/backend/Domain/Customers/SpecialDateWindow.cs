namespace KuyumSmart.Domain.Customers;

/// <summary>
/// Works out which recurring dates fall in the next N days.
/// </summary>
/// <remarks>
/// <para>In a jewelry shop this is not a nicety: a birthday or an anniversary is the single biggest
/// reason someone walks in to buy gold, and a reminder that silently skips a customer costs a sale
/// nobody ever knows was missed.</para>
///
/// <para>Returns month/day pairs rather than a date range, for two reasons. Anniversaries repeat, so
/// a range is the wrong shape — on 25 December a 10 January birthday is sixteen days away, and a
/// range query returns nothing. And a set of pairs matches the indexed month and day columns
/// directly, so the query never does arithmetic per row.</para>
/// </remarks>
public static class SpecialDateWindow
{
    /// <summary>Longest window worth asking for. Past a year every pair repeats.</summary>
    private const int MaxWindowDays = 366;

    /// <summary>
    /// Every recurring day falling in the <paramref name="days"/>-day window starting on
    /// <paramref name="from"/>, inclusive of <paramref name="from"/> itself.
    /// </summary>
    /// <remarks>
    /// Someone whose birthday is today is the most urgent entry on the list, not an excluded edge —
    /// hence inclusive.
    /// </remarks>
    public static IReadOnlyList<MonthDay> Occurrences(DateOnly from, int days)
    {
        if (days <= 0)
            return [];

        var span = Math.Min(days, MaxWindowDays);
        var result = new List<MonthDay>(span + 1);
        var seen = new HashSet<MonthDay>(span + 1);

        for (var offset = 0; offset < span; offset++)
        {
            var date = from.AddDays(offset);

            Add(new MonthDay(date.Month, date.Day));

            // A common year has no 29 February, so walking the calendar never produces one and a
            // customer born on it drops out of the reminder in three years out of four. Fold it onto
            // the 28th: a reminder that arrives a day early is still a reminder, one that never
            // arrives is a lost sale. DaysUntil applies the same fold, so the list and its countdown
            // badge agree.
            if (date is { Month: 2, Day: 28 } && !DateTime.IsLeapYear(date.Year))
                Add(new MonthDay(2, 29));
        }

        return result;

        void Add(MonthDay day)
        {
            if (seen.Add(day))
                result.Add(day);
        }
    }

    /// <summary>
    /// Days from <paramref name="from"/> until <paramref name="day"/> next comes round — <c>0</c>
    /// when it is today, never negative.
    /// </summary>
    public static int DaysUntil(DateOnly from, MonthDay day)
    {
        var next = OnOrAfter(from, day);

        return next.DayNumber - from.DayNumber;
    }

    /// <summary>The first occurrence of <paramref name="day"/> on or after <paramref name="from"/>.</summary>
    private static DateOnly OnOrAfter(DateOnly from, MonthDay day)
    {
        var thisYear = InYear(from.Year, day);

        return thisYear >= from ? thisYear : InYear(from.Year + 1, day);
    }

    /// <summary>
    /// <paramref name="day"/> placed in <paramref name="year"/>, folding 29 February onto the 28th
    /// when that year does not have one.
    /// </summary>
    private static DateOnly InYear(int year, MonthDay day) =>
        new(year, day.Month, Math.Min(day.Day, DateTime.DaysInMonth(year, day.Month)));
}
