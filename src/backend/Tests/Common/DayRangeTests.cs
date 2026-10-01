using KuyumSmart.Application.Common.Models;

namespace KuyumSmart.Tests.Common;

/// <summary>
/// A span of calendar days as it travels in a query string: the ISO 8601 interval <c>2026-09-29/2026-10-01</c>,
/// both ends included. What reaches a handler is always a range; anything else fails binding.
/// </summary>
public class DayRangeTests
{
    [Fact]
    public void AnIsoInterval_ParsesToItsTwoDays()
    {
        Assert.True(DayRange.TryParse("2026-09-29/2026-10-01", null, out var range));

        Assert.Equal(new DateOnly(2026, 9, 29), range.From);
        Assert.Equal(new DateOnly(2026, 10, 1), range.To);
    }

    [Fact]
    public void OneDay_IsARangeOfOne() =>
        Assert.Equal(new DayRange(new DateOnly(2026, 10, 1), new DateOnly(2026, 10, 1)), DayRange.Parse("2026-10-01/2026-10-01", null));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("2026-10-01")]
    [InlineData("2026-10-01/")]
    [InlineData("/2026-10-01")]
    [InlineData("2026-10-01/2026-10-02/2026-10-03")]
    [InlineData("01.10.2026/02.10.2026")]
    [InlineData("2026-10-01T00:00/2026-10-02")]
    public void AnythingButTwoIsoDays_DoesNotParse(string? text) => Assert.False(DayRange.TryParse(text, null, out _));

    /// <summary>A backwards range is a mistake, not an empty one — refused where it enters, so no handler meets one.</summary>
    [Fact]
    public void ABackwardsRange_DoesNotParse() => Assert.False(DayRange.TryParse("2026-10-02/2026-10-01", null, out _));

    [Fact]
    public void ItWritesWhatItReads() =>
        Assert.Equal("2026-09-29/2026-10-01", DayRange.Parse("2026-09-29/2026-10-01", null).ToString());
}
