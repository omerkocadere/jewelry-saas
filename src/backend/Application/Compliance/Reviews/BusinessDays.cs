namespace KuyumSmart.Application.Compliance.Reviews;

/// <summary>Working days after a date — weekends skipped. Public holidays are not known here, so a deadline drawn with
/// this is never later than the law's.</summary>
public static class BusinessDays
{
    public static DateOnly After(DateOnly start, int days)
    {
        var day = start;
        while (days > 0)
        {
            day = day.AddDays(1);
            if (day.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday))
                days--;
        }

        return day;
    }
}
