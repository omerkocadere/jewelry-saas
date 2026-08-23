using KuyumSmart.Domain.ExchangeRates;
using KuyumSmart.Infrastructure.Services.ExchangeRates;

namespace KuyumSmart.Tests.ExchangeRates;

/// <summary>
/// Pins the translation from a Harem price feed to <see cref="ExchangeRate"/> rows.
/// </summary>
/// <remarks>
/// <para><b>The feed mixes units and the mistake is silent.</b> Turkish gold is quoted per gram
/// (<c>ALTIN</c>) but the international symbols (<c>XAUUSD</c>, <c>XAUEUR</c>) are per troy ounce.
/// <c>ExchangeRate.BuyingPrice</c> is read straight back as a gram rate by
/// <c>GetMetalRatesAsync</c>, so an unconverted ounce price misprices every product and every tender
/// by a factor of 31 — a number that still looks like a price.</para>
///
/// <para>The feed cross-checks itself, which is what these tests use: a gram price in USD times
/// <c>USDTRY</c> must land on the lira gram price.</para>
/// </remarks>
public class HaremFeedMapperTests
{
    /// <summary>A real capture, trimmed to the symbols that matter. Values are verbatim.</summary>
    private const string Payload = """
        {"type":"prices","data":{"success":true,"data":[
          {"symbol":"ALTIN","category":"MADEN","bid":6627.34,"ask":6667.35,"timestamp":"2026-05-22T05:41:03.981Z"},
          {"symbol":"XAUUSD","category":"MADEN","bid":4522.29,"ask":4522.80,"timestamp":"2026-05-22T05:41:03.981Z"},
          {"symbol":"XAUEUR","category":"MADEN","bid":3892.9214,"ask":3900.6468,"timestamp":"2026-05-22T05:41:03.997Z"},
          {"symbol":"GUMTRY","category":"MADEN","bid":105.8103,"ask":114.9932,"timestamp":"2026-05-22T05:41:03.981Z"},
          {"symbol":"GUMUSD","category":"MADEN","bid":2.3193,"ask":2.5138,"timestamp":"2026-05-22T05:41:03.981Z"},
          {"symbol":"XAGUSD","category":"MADEN","bid":76.138,"ask":76.189,"timestamp":"2026-05-22T05:41:03.997Z"},
          {"symbol":"USDTRY","category":"DOVIZ","bid":45.6193,"ask":45.7442,"timestamp":"2026-05-22T05:38:15.023Z"},
          {"symbol":"EURTRY","category":"DOVIZ","bid":52.8955,"ask":53.1396,"timestamp":"2026-05-22T05:40:59.964Z"},
          {"symbol":"EURUSD","category":"PARITE","bid":1.1595,"ask":1.1617,"timestamp":"2026-05-22T05:40:36.652Z"},
          {"symbol":"USDRUB","category":"PARITE","bid":0,"ask":0,"timestamp":"0001-01-01T01:04:08.000Z"},
          {"symbol":"CEYREK_YENI","category":"SARRAFIYE","bid":10803,"ask":10900,"timestamp":"2026-05-22T02:41:04.142Z"}
        ]}}
        """;

    private static IReadOnlyDictionary<CurrencyCode, FeedQuote> Map(string json = Payload) =>
        HaremFeedMapper.Parse(json).ToDictionary(q => q.CurrencyCode);

    // ── The unit trap ─────────────────────────────────────────────────────────

    [Fact]
    public void GoldInLira_IsTakenAsQuoted_BecauseTurkishGoldIsPricedPerGram()
    {
        Assert.Equal(6627.34m, Map()[CurrencyCode.XAU_TRY].Bid);
    }

    [Fact]
    public void GoldInDollars_IsConvertedFromOuncesToGrams()
    {
        // 4522.29 / 31.1034768 = 145.3950…  Left unconverted it would be 4522.29, and every gram
        // priced in dollars would come out 31 times too high.
        Assert.Equal(145.3950m, Map()[CurrencyCode.XAU_USD].Bid, precision: 4);
    }

    [Fact]
    public void GoldInEuros_IsConvertedFromOuncesToGrams()
    {
        Assert.Equal(125.1603m, Map()[CurrencyCode.XAU_EUR].Bid, precision: 4);
    }

    [Fact]
    public void TheGramPriceCrossChecksAgainstTheFeedsOwnCurrencyPair()
    {
        // USD per gram × USDTRY must land on the lira gram price. This is the assertion that would
        // have caught an ounce slipping through, and it uses only numbers from the feed itself.
        var rates = Map();
        var impliedTry = rates[CurrencyCode.XAU_USD].Bid * rates[CurrencyCode.USD_TRY].Bid;

        Assert.Equal((double)rates[CurrencyCode.XAU_TRY].Bid, (double)impliedTry, tolerance: 10.0);
    }

    [Fact]
    public void SilverInDollars_ComesFromTheGramQuote_NotTheOunceOne()
    {
        // XAGUSD (76.138/oz → 2.4479/g) and GUMUSD (2.3193/g) disagree by 5.5%; only GUMUSD
        // reconciles with GUMTRY ÷ USDTRY. The feed's own gram quote wins.
        Assert.Equal(2.3193m, Map()[CurrencyCode.XAG_USD].Bid);
    }

    [Fact]
    public void SilverCrossChecksTheSameWay()
    {
        var rates = Map();
        var impliedTry = rates[CurrencyCode.XAG_USD].Bid * rates[CurrencyCode.USD_TRY].Bid;

        Assert.Equal((double)rates[CurrencyCode.XAG_TRY].Bid, (double)impliedTry, tolerance: 0.5);
    }

    // ── Straight pairs ────────────────────────────────────────────────────────

    [Theory]
    [InlineData(CurrencyCode.USD_TRY, 45.6193, 45.7442)]
    [InlineData(CurrencyCode.EUR_TRY, 52.8955, 53.1396)]
    [InlineData(CurrencyCode.EUR_USD, 1.1595, 1.1617)]
    [InlineData(CurrencyCode.XAG_TRY, 105.8103, 114.9932)]
    public void CurrencyPairs_AreTakenAsQuoted(CurrencyCode code, decimal bid, decimal ask)
    {
        var quote = Map()[code];

        Assert.Equal(bid, quote.Bid);
        Assert.Equal(ask, quote.Ask);
    }

    [Fact]
    public void SilverInEuros_IsDerived_BecauseTheFeedDoesNotQuoteIt()
    {
        // GUMUSD ÷ EURUSD = 2.3193 / 1.1595. Derived rather than omitted: a missing pair reads
        // downstream as "silver unavailable", which is a different and wrong answer.
        Assert.Equal(2.0003m, Map()[CurrencyCode.XAG_EUR].Bid, precision: 4);
    }

    // ── What must not get in ──────────────────────────────────────────────────

    [Fact]
    public void AZeroQuote_IsDropped()
    {
        // USDRUB comes through as 0/0 with a year-0001 timestamp. A zero rate is not a cheap rate;
        // it divides into infinity downstream.
        Assert.DoesNotContain(HaremFeedMapper.Parse(Payload), q => q.Bid == 0 || q.Ask == 0);
    }

    [Fact]
    public void SymbolsWithNoCurrencyCode_AreIgnored()
    {
        // Coin prices have no CurrencyCode member; they are priced from the gram rate plus a tenant
        // premium. Silently ignoring them is right — mapping them somewhere would be worse.
        Assert.Equal(9, HaremFeedMapper.Parse(Payload).Count);
    }

    [Fact]
    public void EveryCurrencyCode_IsAccountedFor()
    {
        // A pair nobody maps reads downstream as a provider outage rather than a gap in this file.
        var mapped = Map().Keys.ToHashSet();

        Assert.DoesNotContain(Enum.GetValues<CurrencyCode>(), c => !mapped.Contains(c));
    }

    [Fact]
    public void TheSourceTimestampIsCarried()
    {
        // RateDate is when the market moved; QueryDate is when we looked. Collapsing them loses the
        // only evidence that a provider has gone quiet while still answering.
        Assert.Equal(
            DateTimeOffset.Parse("2026-05-22T05:41:03.981Z", System.Globalization.CultureInfo.InvariantCulture),
            Map()[CurrencyCode.XAU_TRY].RateDate
        );
    }

    [Fact]
    public void AnEmptyOrJunkPayload_YieldsNothingRatherThanThrowing()
    {
        // The feed is someone else's uptime. A parse failure must not take the app down with it.
        Assert.Empty(HaremFeedMapper.Parse("{}"));
        Assert.Empty(HaremFeedMapper.Parse("not json"));
        Assert.Empty(HaremFeedMapper.Parse(""));
    }
}
