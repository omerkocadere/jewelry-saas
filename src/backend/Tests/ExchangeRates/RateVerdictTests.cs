using KuyumSmart.Domain.ExchangeRates;

namespace KuyumSmart.Tests.ExchangeRates;

/// <summary>Pins when a feed's reading may be charged against.</summary>
public class RateVerdictTests
{
    private const int Tolerance = 5;

    private static ExchangeRate Row(decimal buy, decimal sell) =>
        new()
        {
            Provider = Provider.Harem,
            CurrencyCode = CurrencyCode.HAS_ALTIN,
            BuyingPrice = buy,
            SellingPrice = sell,
            QueryDate = DateTimeOffset.UnixEpoch,
            RateDate = DateTimeOffset.UnixEpoch,
        };

    [Fact]
    public void Nothing_read_is_Missing_not_Anomalous()
    {
        // A silent feed is not a wrong one, and the two call for different responses: one is an
        // outage to wait out, the other is data to distrust.
        Assert.Equal(ProviderStatus.Missing, RateVerdict.For(null, 4850m, Tolerance).Status);
    }

    [Theory]
    [InlineData(0, 4860)]
    [InlineData(4850, 0)]
    [InlineData(-1, 4860)]
    public void A_zeroed_leg_is_anomalous_even_when_the_other_looks_right(decimal buy, decimal sell)
    {
        // Metals price off the bid and fiat conversions off the ask. Checking only the leg this
        // caller happens to read would let the other one through, zeroed, into a real price.
        Assert.Equal(ProviderStatus.Anomalous, RateVerdict.For(Row(buy, sell), 4850m, Tolerance).Status);
    }

    [Fact]
    public void Nothing_to_compare_against_skips_the_check_rather_than_failing_it()
    {
        // Just after a gap in the feed there is no baseline. Refusing to price then would keep the
        // counter shut for exactly as long as it takes to fill one.
        var verdict = RateVerdict.For(Row(4850m, 4860m), null, Tolerance);

        Assert.Equal(ProviderStatus.Valid, verdict.Status);
        Assert.Null(verdict.DeviationPercent);
    }

    [Fact]
    public void Inside_tolerance_is_valid_and_still_reports_how_far_it_drifted()
    {
        // The figure is reported on a pass because a deviation creeping toward the threshold is the
        // only warning a feed gives before it breaks.
        var verdict = RateVerdict.For(Row(4900m, 4910m), 4850m, Tolerance);

        Assert.Equal(ProviderStatus.Valid, verdict.Status);
        Assert.Equal(1.0m, verdict.DeviationPercent);
    }

    [Fact]
    public void Past_tolerance_is_anomalous()
    {
        var verdict = RateVerdict.For(Row(9700m, 9720m), 4850m, Tolerance);

        Assert.Equal(ProviderStatus.Anomalous, verdict.Status);
        Assert.Equal(100.0m, verdict.DeviationPercent);
    }

    [Fact]
    public void A_zero_baseline_never_divides()
    {
        // A baseline of zero would be a division by zero, and is meaningless anyway.
        Assert.Equal(ProviderStatus.Valid, RateVerdict.For(Row(4850m, 4860m), 0m, Tolerance).Status);
    }
}
