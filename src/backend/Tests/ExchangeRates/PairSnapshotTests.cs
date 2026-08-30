using KuyumSmart.Domain.ExchangeRates;

namespace KuyumSmart.Tests.ExchangeRates;

/// <summary>
/// Pins which feed prices a trade, and which feeds a screen is told about.
/// </summary>
/// <remarks>
/// <para><b>The second slot used to be a named vendor.</b> That name reached an enum, a DTO field, a
/// dashboard column and a product-row label, and every one of them asserted that a second feed
/// existed. On a deployment where nothing writes to it — which is every deployment today — the
/// dashboard drew a column that was permanently empty, and people learned to read past it. The tests
/// below are what keeps the shape honest: the primary is always reported, and a feed nobody writes to
/// is simply absent.</para>
/// </remarks>
public class PairSnapshotTests
{
    private const CurrencyCode Gold = CurrencyCode.HAS_ALTIN;

    private static ExchangeRate Row(Provider provider, decimal buy = 4850m) =>
        new()
        {
            Provider = provider,
            CurrencyCode = Gold,
            BuyingPrice = buy,
            SellingPrice = buy + 10m,
            QueryDate = DateTimeOffset.UnixEpoch,
            RateDate = DateTimeOffset.UnixEpoch,
        };

    private static ProviderReading Usable(Provider provider) =>
        new(provider, Row(provider), new RateVerdict(ProviderStatus.Valid, null));

    private static ProviderReading Broken(Provider provider) =>
        new(provider, Row(provider), new RateVerdict(ProviderStatus.Anomalous, 40m));

    [Fact]
    public void The_primary_is_traded_on_when_it_is_usable()
    {
        var snapshot = PairSnapshot.Resolve(Gold, [Usable(Provider.Harem), Usable(Provider.Secondary)], true);

        Assert.Equal(Provider.Harem, snapshot.Chosen);
        Assert.False(snapshot.IsFallback);
    }

    [Fact]
    public void A_disagreeing_substitute_does_not_veto_the_primary()
    {
        // Two feeds quoting a moving metal seconds apart differ routinely. Letting that close the
        // counter would take pricing away during exactly the volatility it is needed for.
        var snapshot = PairSnapshot.Resolve(Gold, [Usable(Provider.Harem), Broken(Provider.Secondary)], true);

        Assert.Equal(Provider.Harem, snapshot.Chosen);
    }

    [Fact]
    public void A_substitute_carries_the_price_when_the_primary_is_broken()
    {
        var snapshot = PairSnapshot.Resolve(Gold, [Broken(Provider.Harem), Usable(Provider.Secondary)], true);

        Assert.Equal(Provider.Secondary, snapshot.Chosen);
        Assert.True(snapshot.IsFallback);
    }

    [Fact]
    public void Fallback_off_means_the_primary_or_nothing()
    {
        var snapshot = PairSnapshot.Resolve(Gold, [Broken(Provider.Harem), Usable(Provider.Secondary)], false);

        Assert.True(snapshot.IsUnavailable);
        Assert.Null(snapshot.Chosen);
    }

    [Fact]
    public void A_feed_nobody_writes_to_is_absent_rather_than_reported_empty()
    {
        // The ordinary case: one feed exists. A screen must not draw a slot for the other.
        var snapshot = PairSnapshot.Resolve(Gold, [Usable(Provider.Harem)], true);

        Assert.Equal([Provider.Harem], snapshot.Readings.Select(r => r.Provider));
    }

    [Fact]
    public void A_silent_primary_is_still_reported_because_that_is_an_incident()
    {
        // Nothing was read for either feed. The primary going quiet has to be visible; the other
        // still has nothing to say about it.
        var snapshot = PairSnapshot.Resolve(Gold, [], true);

        var only = Assert.Single(snapshot.Readings);
        Assert.Equal(Provider.Harem, only.Provider);
        Assert.Equal(ProviderStatus.Missing, only.Verdict.Status);
        Assert.True(snapshot.IsUnavailable);
    }

    [Fact]
    public void Readings_come_back_in_priority_order_regardless_of_input_order()
    {
        var snapshot = PairSnapshot.Resolve(Gold, [Usable(Provider.Secondary), Usable(Provider.Harem)], true);

        Assert.Equal([Provider.Harem, Provider.Secondary], snapshot.Readings.Select(r => r.Provider));
    }

    [Fact]
    public void The_traded_price_comes_from_the_chosen_feed()
    {
        var harem = new ProviderReading(Provider.Harem, Row(Provider.Harem, 4850m), new(ProviderStatus.Anomalous, 40m));
        var second = new ProviderReading(
            Provider.Secondary,
            Row(Provider.Secondary, 4900m),
            new(ProviderStatus.Valid, null)
        );

        var snapshot = PairSnapshot.Resolve(Gold, [harem, second], true);

        Assert.Equal(4900m, snapshot.ChosenRate!.BuyingPrice);
    }
}
