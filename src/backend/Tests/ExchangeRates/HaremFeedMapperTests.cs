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
///
/// <para><b>It also restates the same coin several ways.</b> Alongside each plain coin symbol sit
/// <c>DS_</c>-prefixed rows holding a has-gram equivalent, a workmanship figure, or a mirror of the
/// price — and two captures disagreed about which exist and what units they carry. The plain symbol
/// is the one that was consistent, and these tests keep the noisy ones out.</para>
/// </remarks>
public class HaremFeedMapperTests
{
    /// <summary>
    /// A real capture, trimmed to the symbols that matter. Values are verbatim.
    /// </summary>
    /// <remarks>
    /// Categories are deliberately wrong in places, matching what the provider actually sent:
    /// <c>ATA5_YENI</c> arrives as <c>DOVIZ</c> here and as <c>SARRAFIYE</c> elsewhere. Nothing may
    /// read that field.
    /// </remarks>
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
          {"symbol":"CEYREK_ESKI","category":"SARRAFIYE","bid":10690,"ask":10806,"timestamp":"2026-05-22T02:41:04.142Z"},
          {"symbol":"CEYREK_YENI","category":"SARRAFIYE","bid":10803,"ask":10900,"timestamp":"2026-05-22T02:41:04.142Z"},
          {"symbol":"YARIM_ESKI","category":"SARRAFIYE","bid":21207,"ask":21446,"timestamp":"2026-05-22T02:41:04.142Z"},
          {"symbol":"YARIM_YENI","category":"SARRAFIYE","bid":21605,"ask":21793,"timestamp":"2026-05-22T02:41:04.142Z"},
          {"symbol":"TEK_ESKI","category":"SARRAFIYE","bid":42514,"ask":42858,"timestamp":"2026-05-22T02:41:04.142Z"},
          {"symbol":"TEK_YENI","category":"SARRAFIYE","bid":43078,"ask":43445,"timestamp":"2026-05-22T02:41:04.142Z"},
          {"symbol":"ATA_ESKI","category":"SARRAFIYE","bid":43840,"ask":44225,"timestamp":"2026-05-22T02:41:04.142Z"},
          {"symbol":"ATA_YENI","category":"SARRAFIYE","bid":44204,"ask":44579,"timestamp":"2026-05-22T02:41:04.142Z"},
          {"symbol":"GREMESE_ESKI","category":"SARRAFIYE","bid":106037,"ask":107396,"timestamp":"2026-05-22T02:41:04.142Z"},
          {"symbol":"GREMESE_YENI","category":"SARRAFIYE","bid":107363,"ask":108729,"timestamp":"2026-05-22T02:41:04.142Z"},
          {"symbol":"ATA5_ESKI","category":"SARRAFIYE","bid":219364,"ask":221743,"timestamp":"2026-05-22T02:41:04.142Z"},
          {"symbol":"ATA5_YENI","category":"DOVIZ","bid":220027,"ask":223410,"timestamp":"2026-05-22T02:41:04.142Z"},
          {"symbol":"AYAR22","category":"SARRAFIYE","bid":6028.55,"ask":6313.75,"timestamp":"2026-05-22T02:41:05.622Z"},
          {"symbol":"AYAR14","category":"SARRAFIYE","bid":3621.11,"ask":4833.62,"timestamp":"2026-05-22T02:41:05.622Z"},
          {"symbol":"KULCEALTIN","category":"SARRAFIYE","bid":6594.18,"ask":6687.45,"timestamp":"2026-05-22T02:41:04.142Z"},
          {"symbol":"DS_CEYREK_ESKI","category":"DOVIZ","bid":9999,"ask":9999,"timestamp":"2026-05-22T02:40:06.783Z"},
          {"symbol":"DS_CEYREK_ESKI_HAS_alis","category":"SARRAFIYE","bid":1.613,"ask":0,"timestamp":"2026-05-22T02:40:06.784Z"},
          {"symbol":"DS_CEYREK_YENI_TL_satis","category":"SARRAFIYE","bid":0,"ask":135,"timestamp":"2026-05-22T02:40:06.784Z"}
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

    /// <summary>
    /// Symbols already quoted in the unit we store pass through untouched — pairs per unit, coins per
    /// piece in lira. Only the ounce-denominated gold symbols above are converted.
    /// </summary>
    [Theory]
    [InlineData(CurrencyCode.USD_TRY, 45.6193, 45.7442)]
    [InlineData(CurrencyCode.EUR_TRY, 52.8955, 53.1396)]
    [InlineData(CurrencyCode.EUR_USD, 1.1595, 1.1617)]
    [InlineData(CurrencyCode.XAG_TRY, 105.8103, 114.9932)]
    [InlineData(CurrencyCode.CEYREK_ESKI, 10690, 10806)]
    [InlineData(CurrencyCode.CEYREK_YENI, 10803, 10900)]
    [InlineData(CurrencyCode.YARIM_ESKI, 21207, 21446)]
    [InlineData(CurrencyCode.YARIM_YENI, 21605, 21793)]
    [InlineData(CurrencyCode.ATA_ESKI, 43840, 44225)]
    [InlineData(CurrencyCode.ATA_YENI, 44204, 44579)]
    public void QuotesInTheStoredUnit_AreTakenAsQuoted(CurrencyCode code, decimal bid, decimal ask)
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

    // ── Minted coins ──────────────────────────────────────────────────────────

    [Theory]
    [InlineData(CurrencyCode.TAM_ESKI, 42514)] // provider calls it TEK
    [InlineData(CurrencyCode.TAM_YENI, 43078)]
    [InlineData(CurrencyCode.GREMSE_ESKI, 106037)] // provider spells it GREMESE
    [InlineData(CurrencyCode.GREMSE_YENI, 107363)]
    [InlineData(CurrencyCode.BESIBIRLIK_ESKI, 219364)] // provider calls it ATA5
    [InlineData(CurrencyCode.BESIBIRLIK_YENI, 220027)]
    public void CoinsTheProviderNamesDifferently_LandOnOurName(CurrencyCode code, decimal bid)
    {
        Assert.Equal(bid, Map()[code].Bid);
    }

    [Fact]
    public void EskiAndYeni_ArriveAsTwoDifferentPrices()
    {
        // The whole reason they are separate rows. Collapse them and every coin that crosses the
        // counter settles at the wrong number — 113 lira apart on a çeyrek, at this capture.
        var rates = Map();

        Assert.NotEqual(rates[CurrencyCode.CEYREK_ESKI].Bid, rates[CurrencyCode.CEYREK_YENI].Bid);
    }

    [Fact]
    public void ACoinsCategory_IsNotRead()
    {
        // ATA5_YENI sits under DOVIZ in this capture and SARRAFIYE in another. Matching on category
        // would drop it in one of the two, and nothing on screen would say why.
        Assert.Equal(220027m, Map()[CurrencyCode.BESIBIRLIK_YENI].Bid);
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
    public void ACoinQuotedAtZero_IsDroppedRatherThanSoldForNothing()
    {
        // The provider zeroes a symbol it has no data for. Stored, it would pre-fill the counter with
        // a çeyrek worth nothing — and a seller who does not look sells it at that.
        const string zeroed = """
            {"data":{"data":[
              {"symbol":"CEYREK_ESKI","category":"SARRAFIYE","bid":0,"ask":0,"timestamp":"2026-05-22T02:41:04.142Z"}
            ]}}
            """;

        Assert.Empty(HaremFeedMapper.Parse(zeroed));
    }

    [Fact]
    public void ScrapAndBullionSymbols_AreIgnored_BecauseTheProviderQuotesNoScrap()
    {
        // AYAR22 / AYAR14 / KULCEALTIN price finished goods and bullion, not scrap. Read as scrap,
        // AYAR14's ask puts the shop selling scrap 24% over hallmark — a jewelry price. What a shop
        // pays for scrap stays its own milyem.
        var mapped = Map();

        Assert.DoesNotContain(mapped.Values, q => q.Bid is 6028.55m or 3621.11m or 6594.18m);
    }

    [Fact]
    public void TheProvidersRestatedCoinRows_AreIgnored()
    {
        // DS_CEYREK_ESKI mirrors the price, DS_*_HAS_alis restates it in has grams, DS_*_TL_satis in
        // workmanship. Two captures disagreed on which exist and what units they hold; the plain
        // symbol is the one that did not move.
        var ceyrek = Map()[CurrencyCode.CEYREK_ESKI];

        Assert.Equal(10690m, ceyrek.Bid); // not 9999, and not 1.613
        Assert.DoesNotContain(Map().Values, q => q.Ask == 135m);
    }

    [Fact]
    public void EveryCurrencyCode_IsAccountedFor()
    {
        // A symbol nobody maps reads downstream as a provider outage rather than a gap in this file.
        // Reşat and hamit are absent from the enum for exactly that reason: no provider quotes them,
        // so giving them a code would report a permanent outage instead of "type a price".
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
