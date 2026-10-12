using System.Globalization;
using KuyumSmart.Application.Compliance.Reviews;

namespace KuyumSmart.Tests.Compliance;

public class BusinessDaysTests
{
    [Theory]
    [InlineData("2026-10-12", 10, "2026-10-26")] // Monday + 10 working days
    [InlineData("2026-10-16", 1, "2026-10-19")] // Friday + 1 → Monday
    [InlineData("2026-10-17", 1, "2026-10-19")] // Saturday + 1 → Monday
    public void AddingWorkingDays_SkipsWeekends(string start, int days, string expected) =>
        Assert.Equal(
            DateOnly.Parse(expected, CultureInfo.InvariantCulture),
            BusinessDays.After(DateOnly.Parse(start, CultureInfo.InvariantCulture), days)
        );
}
