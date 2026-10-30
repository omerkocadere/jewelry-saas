using KuyumSmart.Domain.ExchangeRates;

namespace KuyumSmart.Tests.ExchangeRates;

/// <summary>
/// Pins the reference price the anomaly detector judges an incoming rate against.
/// </summary>
/// <remarks>
/// <para><b>The baseline is built from the ticks that precede the one being judged, so a corrupt
/// tick is in the baseline of the ticks after it.</b> That is the case these tests exist for. Under
/// the average this used to be, one row at twice the real price lifted a ten-row baseline about a
/// tenth — past <c>MaxDeviationPercentage</c> — and the correct rates behind it were rejected until
/// the bad row aged out. The tenant lost live pricing for ten ticks because of one.</para>
///
/// <para>Nothing about the numbers gives that away afterwards: the rejected rates were right, and
/// the log says "anomaly detected" about each of them.</para>
/// </remarks>
public class RateBaselineTests
{
    [Fact]
    public void Median_of_an_odd_count_is_the_middle_value()
    {
        Assert.Equal(4850m, RateBaseline.From([4849m, 4851m, 4850m]));
    }

    [Fact]
    public void Median_of_an_even_count_averages_the_two_middle_values()
    {
        // Neither side of the split is older or newer in any meaningful sense — the rows arrive
        // seconds apart — so the baseline sits between them rather than picking one.
        Assert.Equal(4850m, RateBaseline.From([4848m, 4849m, 4851m, 4852m]));
    }

    [Fact]
    public void One_corrupt_tick_does_not_move_the_baseline()
    {
        // Nine real gram prices and a doubled row, the classic shifted-decimal / wrong-symbol shape.
        decimal[] prices = [4850m, 4851m, 4849m, 4852m, 4850m, 4848m, 4851m, 4850m, 9700m];

        var baseline = RateBaseline.From(prices);
        Assert.NotNull(baseline);

        Assert.Equal(4850m, baseline);

        // The rate that follows is correct, and must read as such: under an average this baseline
        // would be ~5389 and a 4851 quote would deviate 10% — rejected, wrongly.
        var deviation = Math.Abs(4851m - baseline.Value) / baseline.Value * 100;
        Assert.True(deviation < 5m, $"a correct rate deviated {deviation:F1}% from the baseline");
    }

    [Fact]
    public void The_corrupt_tick_itself_is_still_caught()
    {
        // Immunity to the outlier must not cost the detection it exists for.
        var baseline = RateBaseline.From([4850m, 4851m, 4849m, 4852m, 4850m]);
        Assert.NotNull(baseline);

        var deviation = Math.Abs(9700m - baseline.Value) / baseline.Value * 100;
        Assert.True(deviation > 5m, $"a doubled rate only deviated {deviation:F1}%");
    }

    [Fact]
    public void Zeroed_rows_never_define_normal()
    {
        // A provider that zeroes a leg is broken. Letting those rows into the baseline would drag it
        // toward zero and make the live feed look like the anomaly.
        Assert.Equal(4850m, RateBaseline.From([0m, 4850m, 0m]));
    }

    [Fact]
    public void No_usable_rows_means_no_baseline_rather_than_a_zero_one()
    {
        // Null skips the deviation check; zero would divide by it.
        Assert.Null(RateBaseline.From([]));
        Assert.Null(RateBaseline.From([0m, -1m]));
    }

    [Fact]
    public void A_single_preceding_row_is_a_usable_baseline()
    {
        // Just after a gap in the feed there is one row to compare against. It is thin, but it is
        // not nothing, and treating it as nothing would skip the check exactly when the feed is
        // least trustworthy.
        Assert.Equal(4850m, RateBaseline.From([4850m]));
    }
}
