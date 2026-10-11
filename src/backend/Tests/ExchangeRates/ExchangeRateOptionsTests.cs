using System.ComponentModel.DataAnnotations;
using KuyumSmart.Infrastructure.Services.ExchangeRates;

namespace KuyumSmart.Tests.ExchangeRates;

public class ExchangeRateOptionsTests
{
    /// <summary>
    /// Harem writes every fifteen minutes at the weekend — gaps of 15.0 to 15.2 minutes, measured on
    /// 2026-08-29/30. A window of exactly fifteen lapses for seconds before every write, and in those
    /// seconds the counter asks for a typed rate and a price screen says "ask for a price".
    /// </summary>
    [Fact]
    public void TheFreshnessWindow_OutlastsTheFeedsSlowestNormalCadence() =>
        Assert.True(new ExchangeRateOptions().MaxRateAgeMinutes >= 20);

    /// <summary>A basket's rates hold for ten minutes unless the deployment says otherwise.</summary>
    [Fact]
    public void ARateLock_LivesTenMinutes_UnlessConfigured() =>
        Assert.Equal(10, new ExchangeRateOptions().RateLockMinutes);

    /// <summary>A lock of no length is no lock, and one of hours is a stale rate somebody could keep selling at.</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(61)]
    public void ARateLockOutsideOneToSixtyMinutes_FailsAtStartup(int minutes)
    {
        var options = new ExchangeRateOptions { RateLockMinutes = minutes };

        Assert.False(
            Validator.TryValidateObject(options, new ValidationContext(options), null, validateAllProperties: true)
        );
    }
}
