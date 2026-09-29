using System.Text.Json;
using KuyumSmart.Api.Common;

namespace KuyumSmart.Tests.PriceScreens;

/// <summary>
/// Opening a code costs the server memory, so it is budgeted per address; typing one is budgeted per
/// user. Polling for a claim costs nothing and is left to the global limit. appsettings.json repeats the
/// defaults, and a value left behind there would override the code.
/// </summary>
public class PriceScreenRateLimitTests
{
    [Fact]
    public void OpeningAndClaimingACode_AreTenAMinute()
    {
        var options = new RateLimitingOptions();

        Assert.Equal((10, TimeSpan.FromMinutes(1)), (options.PriceScreenCode.PermitLimit, options.PriceScreenCode.Window));
        Assert.Equal((10, TimeSpan.FromMinutes(1)), (options.PriceScreenClaim.PermitLimit, options.PriceScreenClaim.Window));
    }

    [Fact]
    public void AppSettings_SaysTheSame_AndNoLongerNamesTheOldPolicy()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "appsettings.json");
        using var json = JsonDocument.Parse(File.ReadAllText(path));
        var section = json.RootElement.GetProperty("RateLimiting");

        Assert.False(section.TryGetProperty("PriceScreenPairing", out _));
        Assert.Equal(10, section.GetProperty("PriceScreenCode").GetProperty("PermitLimit").GetInt32());
        Assert.Equal(10, section.GetProperty("PriceScreenClaim").GetProperty("PermitLimit").GetInt32());
    }
}
