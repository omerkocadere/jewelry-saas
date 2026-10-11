using KuyumSmart.Domain.Counterparties;

namespace KuyumSmart.Tests.Counterparties;

/// <summary>
/// Pins the "whose birthday is coming up" window.
/// </summary>
/// <remarks>
/// <para>In a jewelry shop this is not a nicety — a birthday or an anniversary is the single biggest
/// reason someone walks in to buy gold. A reminder that silently skips a customer costs a sale
/// nobody ever knows was missed.</para>
///
/// <para>Two ways to skip one silently, both handled here: the window crossing New Year (on
/// 25 December, a 10 January birthday is two weeks away, not eleven months), and 29 February
/// (which is not a day at all in three years out of four).</para>
///
/// <para>Anniversaries repeat, so the window is a set of month/day pairs rather than a date range.
/// That also keeps it index-friendly: the query matches persisted month and day columns.</para>
/// </remarks>
public class SpecialDateWindowTests
{
    private static readonly DateOnly ChristmasDay = new(2026, 12, 25);

    [Fact]
    public void Occurrences_CoverTodayAndEveryDayInTheWindow()
    {
        var days = SpecialDateWindow.Occurrences(new DateOnly(2026, 3, 10), days: 3);

        Assert.Equal([new(3, 10), new(3, 11), new(3, 12)], days);
    }

    [Fact]
    public void Occurrences_IncludeToday()
    {
        // Someone whose birthday is today is the most urgent entry on the list, not an excluded edge.
        Assert.Contains(new MonthDay(3, 10), SpecialDateWindow.Occurrences(new DateOnly(2026, 3, 10), days: 1));
    }

    [Fact]
    public void Occurrences_WrapAcrossNewYear()
    {
        var days = SpecialDateWindow.Occurrences(ChristmasDay, days: 20);

        // The reason this test exists: an anniversary repeats, so 10 January is 16 days away on
        // Christmas Day. A naive date range returns nothing at all here.
        Assert.Contains(new MonthDay(1, 10), days);
        Assert.Contains(new MonthDay(12, 31), days);
        Assert.Contains(new MonthDay(1, 1), days);
    }

    [Fact]
    public void Occurrences_WrappingNewYear_StopAtTheWindowEdge()
    {
        var days = SpecialDateWindow.Occurrences(ChristmasDay, days: 20);

        Assert.Contains(new MonthDay(1, 13), days);
        Assert.DoesNotContain(new MonthDay(1, 14), days);
    }

    [Fact]
    public void Occurrences_InALeapYear_IncludeTheTwentyNinth()
    {
        var days = SpecialDateWindow.Occurrences(new DateOnly(2028, 2, 27), days: 4);

        Assert.Contains(new MonthDay(2, 29), days);
    }

    [Fact]
    public void Occurrences_InACommonYear_StillFindALeapDayBirthday()
    {
        // 2027 has no 29 February, so walking the calendar never produces one — and a customer born
        // on it would drop out of the reminder in three years out of four. They are folded onto
        // 28 February: a reminder that arrives a day early is a reminder; one that never arrives is
        // a lost sale.
        var days = SpecialDateWindow.Occurrences(new DateOnly(2027, 2, 26), days: 4);

        Assert.Contains(new MonthDay(2, 28), days);
        Assert.Contains(new MonthDay(2, 29), days);
    }

    [Fact]
    public void Occurrences_InACommonYear_DoNotInventALeapDayOutsideTheWindow()
    {
        var days = SpecialDateWindow.Occurrences(new DateOnly(2027, 3, 1), days: 5);

        Assert.DoesNotContain(new MonthDay(2, 29), days);
    }

    [Fact]
    public void Occurrences_AreDistinct()
    {
        // A window longer than a year would otherwise repeat every pair and blow up the IN clause.
        var days = SpecialDateWindow.Occurrences(new DateOnly(2026, 6, 1), days: 400);

        Assert.Equal(days.Count, days.Distinct().Count());
    }

    [Fact]
    public void Occurrences_NeverExceedAFullYear()
    {
        Assert.True(SpecialDateWindow.Occurrences(new DateOnly(2026, 6, 1), days: 400).Count <= 366);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    public void Occurrences_OfANonPositiveWindow_AreEmpty(int days)
    {
        Assert.Empty(SpecialDateWindow.Occurrences(new DateOnly(2026, 6, 1), days));
    }

    // ── "42 days to go" ───────────────────────────────────────────────────────

    [Fact]
    public void DaysUntil_IsZero_ForToday()
    {
        Assert.Equal(0, SpecialDateWindow.DaysUntil(new DateOnly(2026, 3, 10), new MonthDay(3, 10)));
    }

    [Fact]
    public void DaysUntil_CountsForwardWithinTheYear()
    {
        Assert.Equal(5, SpecialDateWindow.DaysUntil(new DateOnly(2026, 3, 10), new MonthDay(3, 15)));
    }

    [Fact]
    public void DaysUntil_WrapsToNextYear_ForADateAlreadyPast()
    {
        // 25 December → 10 January is 16 days, not −349.
        Assert.Equal(16, SpecialDateWindow.DaysUntil(ChristmasDay, new MonthDay(1, 10)));
    }

    [Fact]
    public void DaysUntil_ALeapDay_InACommonYear_LandsOnTheTwentyEighth()
    {
        // Same fold as the window, so the badge and the list agree.
        Assert.Equal(
            SpecialDateWindow.DaysUntil(new DateOnly(2027, 2, 1), new MonthDay(2, 28)),
            SpecialDateWindow.DaysUntil(new DateOnly(2027, 2, 1), new MonthDay(2, 29))
        );
    }

    [Fact]
    public void DaysUntil_AgreesWithTheWindow()
    {
        // The two are read together — a row shown in the list carries its own countdown — so they
        // cannot disagree about what is inside the window.
        var today = ChristmasDay;
        const int window = 20;

        foreach (var day in SpecialDateWindow.Occurrences(today, window))
            Assert.InRange(SpecialDateWindow.DaysUntil(today, day), 0, window - 1);
    }
}
