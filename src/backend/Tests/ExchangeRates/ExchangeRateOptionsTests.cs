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
}
