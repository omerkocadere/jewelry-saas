using KuyumSmart.Application.Common.Extensions;

namespace KuyumSmart.Tests.Common;

/// <summary>
/// Online orders arrive around the clock, so a day-shaped filter over them has to open at the tenant's
/// midnight: at UTC's, an order placed at 01:30 Istanbul would be filed under the day before.
/// </summary>
public class TenantMidnightTests
{
    [Fact]
    public void ATenantDay_OpensAtIstanbulMidnight_ThreeHoursBeforeUtcs()
    {
        var opens = new DateOnly(2026, 9, 30).AtTenantMidnight();

        Assert.Equal(new DateTimeOffset(2026, 9, 29, 21, 0, 0, TimeSpan.Zero), opens.ToUniversalTime());
    }

    [Fact]
    public void AnOrderAtHalfPastOneInTheNight_FallsInsideItsOwnTenantDay()
    {
        var day = new DateOnly(2026, 9, 30);
        var placed = new DateTimeOffset(2026, 9, 30, 1, 30, 0, TimeSpan.FromHours(3));

        Assert.InRange(placed, day.AtTenantMidnight(), day.AddDays(1).AtTenantMidnight().AddTicks(-1));
    }
}
