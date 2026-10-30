using KuyumSmart.Domain.ExchangeRates;
using KuyumSmart.Infrastructure.Services.ExchangeRates;

namespace KuyumSmart.Tests.ExchangeRates;

/// <summary>
/// Pins the translation from a Harem price feed to <see cref="ExchangeRate"/> rows.
/// </summary>
/// <remarks>
/// <para><b>The feed carries the same gold several ways and the mistake is silent.</b> Per gram
/// (<c>ALTIN</c>, <c>USDPURE</c>, <c>PAREUR</c>), per troy ounce (<c>XAUUSD</c>, <c>XAUEUR</c>), and
/// again as a manufactured bar (<c>KULCEALTIN</c>). <c>ExchangeRate.BuyingPrice</c> is read straight
/// back as a gram rate, so an unconverted ounce misprices every product by a factor of 31 — a number
/// that still looks like a price. Only the per-gram symbols are mapped: a conversion that is never
/// written cannot be written wrongly.</para>
///
/// <para><b>Has and bullion are different instruments.</b> <c>ALTIN</c> is the metal, the reference
/// scrap is valued against; <c>KULCEALTIN</c> is a stamped bar with its own market, bid under has and
/// ask over it. Pricing a bar off has cost the tenant on both sides of the trade.</para>
///
/// <para>The feed cross-checks itself, which is what these tests use: a gram price in USD times
/// <c>USDTRY</c> must land on the lira gram price.</para>
///
/// <para><b>It also quotes every sarrafiye, several ways, and none of it is read.</b> A coin is valued
/// from the tenant's has multipliers at the has altın rate, so a per-piece lira quote — plain or under a
/// <c>DS_</c> prefix — has no row to land on. The feed keeps sending them, and these tests keep all of
/// them out.</para>
/// </remarks>
public class HaremFeedMapperTests
{
    /// <summary>
    /// A real capture, trimmed to the symbols that matter. Values are verbatim.
    /// </summary>
    /// <remarks>
    /// Categories are deliberately wrong in places, matching what the provider actually sent:
    /// <c>ATA5_YENI</c> arrives as <c>DOVIZ</c> here and as <c>SARRAFIYE</c> elsewhere. Nothing may
    /// read that field. The coin rows stay in the capture because the live feed still sends them.
    /// </remarks>
    private const string Payload = """
        {"type":"prices","data":{"success":true,"data":[
          {"symbol":"ALTIN","category":"MADEN","bid":6627.34,"ask":6667.35,"timestamp":"2026-05-22T05:41:03.981Z"},
          {"symbol":"USDPURE","category":"DOVIZ","bid":145.2100,"ask":145.8300,"timestamp":"2026-05-22T05:41:03.981Z"},
          {"symbol":"PAREUR","category":"MADEN","bid":125.2400,"ask":125.5100,"timestamp":"2026-05-22T05:41:03.997Z"},
          {"symbol":"XAUUSD","category":"MADEN","bid":4522.29,"ask":4522.80,"timestamp":"2026-05-22T05:41:03.981Z"},
          {"symbol":"XAUEUR","category":"MADEN","bid":3892.9214,"ask":3900.6468,"timestamp":"2026-05-22T05:41:03.997Z"},
          {"symbol":"EURKG","category":"DOVIZ","bid":125240,"ask":125510,"timestamp":"2026-05-22T05:41:03.997Z"},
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

    /// <summary>
    /// Every sarrafiye symbol the capture above carries, whole and spelled as the provider spells them.
    /// </summary>
    /// <remarks>
    /// <para><b>Whole symbols, never a pattern.</b> The assertion was
    /// <c>DoesNotMatch("CEYREK|YARIM|TEK_|ATA|GREMESE", …)</c> — a list of fragments that left
    /// <c>BESIBIRLIK</c> out altogether, and whose one awkward spelling could have matched nothing and
    /// passed anyway. A pattern that matches nothing is a green test that checks nothing.</para>
    ///
    /// <para><see cref="EveryCoinSymbolListedHere_IsOneTheCaptureCarries"/> is what keeps this honest: a
    /// symbol spelled wrong fails there rather than quietly widening what is allowed through.</para>
    /// </remarks>
    private static readonly string[] CoinSymbols =
    [
        "CEYREK_ESKI",
        "CEYREK_YENI",
        "YARIM_ESKI",
        "YARIM_YENI",
        "TEK_ESKI",
        "TEK_YENI",
        "ATA_ESKI",
        "ATA_YENI",
        "GREMESE_ESKI",
        "GREMESE_YENI",
        "ATA5_ESKI",
        "ATA5_YENI",
        // The DS_ restatements of the same pieces — a lira price, a has price and a per-side price.
        "DS_CEYREK_ESKI",
        "DS_CEYREK_ESKI_HAS_alis",
        "DS_CEYREK_YENI_TL_satis",
    ];

    /// <summary>
    /// The same coins under names that have been used before — <c>BESIBIRLIK_*</c> is what
    /// <c>ATA5_*</c> was called, and the gremse was spelled without the provider's second E.
    /// </summary>
    /// <remarks>
    /// Absent from the capture, so they cannot be pinned against it. They are here because
    /// <c>ExchangeRates</c> still holds rows under these codes and the external writer may still send
    /// them; <see cref="APayloadOfNothingButCoins_YieldsNothing"/> proves each one is ignored.
    /// </remarks>
    private static readonly string[] RenamedCoinSymbols =
    [
        "BESIBIRLIK_ESKI",
        "BESIBIRLIK_YENI",
        "GREMSE_ESKI",
        "GREMSE_YENI",
    ];

    /// <summary>Every coin symbol this file knows of, however spelled — the mapper ignores case too.</summary>
    private static HashSet<string> EveryCoinSymbol() =>
        new(CoinSymbols.Concat(RenamedCoinSymbols), StringComparer.OrdinalIgnoreCase);

    private static IReadOnlyDictionary<CurrencyCode, FeedQuote> Map(string json = Payload) =>
        HaremFeedMapper.Parse(json).ToDictionary(q => q.CurrencyCode);

    // ── The unit trap ─────────────────────────────────────────────────────────

    [Fact]
    public void GoldInLira_IsTakenAsQuoted_BecauseTurkishGoldIsPricedPerGram()
    {
        Assert.Equal(6627.34m, Map()[CurrencyCode.HAS_ALTIN].Bid);
    }

    [Fact]
    public void GoldInDollarsAndEuros_ComeFromTheGramSymbols_NotTheOunceOrKiloOnes()
    {
        // The payload prices the same gold five ways. USDPURE and PAREUR are already per gram and are
        // taken as they stand; XAUUSD and XAUEUR are per ounce and EURKG per kilo, and all three are
        // left unmapped. No division is written anywhere, which is the only way to be sure none is
        // written wrongly.
        var rates = Map();

        Assert.Equal(145.2100m, rates[CurrencyCode.HAS_USD].Bid);
        Assert.Equal(125.2400m, rates[CurrencyCode.HAS_EUR].Bid);

        // 4522.29 read as a gram price is 31× too high; 125240 is 1000×. Neither may reach a row.
        Assert.DoesNotContain(rates.Values, q => q.Bid is 4522.29m or 3892.9214m or 125240m);
    }

    [Fact]
    public void Bullion_IsItsOwnQuote_NotTheHasPrice()
    {
        // KULCEALTIN is a manufactured bar, ALTIN is the metal, and the provider prices them apart:
        // the bar bids under has and asks over it. Reading a bar off has overpays the customer buying
        // and undercharges them selling — about 27 lira a gram each way on the live feed.
        var rates = Map();

        Assert.Equal(6594.18m, rates[CurrencyCode.GRAM_ALTIN].Bid);
        Assert.Equal(6687.45m, rates[CurrencyCode.GRAM_ALTIN].Ask);

        Assert.True(rates[CurrencyCode.GRAM_ALTIN].Bid < rates[CurrencyCode.HAS_ALTIN].Bid);
        Assert.True(rates[CurrencyCode.GRAM_ALTIN].Ask > rates[CurrencyCode.HAS_ALTIN].Ask);
    }

    [Fact]
    public void TheGramPriceCrossChecksAgainstTheFeedsOwnCurrencyPair()
    {
        // USD per gram × USDTRY must land on the lira gram price. This is the assertion that would
        // have caught an ounce slipping through, and it uses only numbers from the feed itself.
        var rates = Map();
        var impliedTry = rates[CurrencyCode.HAS_USD].Bid * rates[CurrencyCode.USD_TRY].Bid;

        Assert.Equal((double)rates[CurrencyCode.HAS_ALTIN].Bid, (double)impliedTry, tolerance: 10.0);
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

        Assert.Equal((double)rates[CurrencyCode.GUMUS_TL].Bid, (double)impliedTry, tolerance: 0.5);
    }

    // ── Straight pairs ────────────────────────────────────────────────────────

    /// <summary>
    /// Symbols already quoted in the unit we store pass through untouched — pairs per unit, metals per
    /// gram. Nothing is converted: the ounce- and kilo-denominated symbols above are simply not mapped.
    /// </summary>
    [Theory]
    [InlineData(CurrencyCode.USD_TRY, 45.6193, 45.7442)]
    [InlineData(CurrencyCode.EUR_TRY, 52.8955, 53.1396)]
    [InlineData(CurrencyCode.EUR_USD, 1.1595, 1.1617)]
    [InlineData(CurrencyCode.GUMUS_TL, 105.8103, 114.9932)]
    public void QuotesInTheStoredUnit_AreTakenAsQuoted(CurrencyCode code, decimal bid, decimal ask)
    {
        var quote = Map()[code];

        Assert.Equal(bid, quote.Bid);
        Assert.Equal(ask, quote.Ask);
    }

    [Fact]
    public void SilverInEuros_IsDerived_BecauseTheFeedDoesNotQuoteIt()
    {
        // Derived rather than omitted: a missing pair reads downstream as "silver unavailable",
        // which is a different and wrong answer.
        var cross = Map()[CurrencyCode.XAG_EUR];

        // Each side crosses against the OPPOSITE side of EURUSD, because that is the trade a tenant can
        // actually put on. Realising the bid means selling silver at 2.3193 USD and buying euros at
        // the 1.1617 ask; the ask means buying silver at 2.5138 and funding it by selling euros at
        // the 1.1595 bid.
        Assert.Equal(1.9965m, cross.Bid, precision: 4);
        Assert.Equal(2.1680m, cross.Ask, precision: 4);
    }

    [Fact]
    public void SilverInEuros_IsNotNarrowerThanTheSilverItCameFrom()
    {
        // The bug this pins. Dividing bid by bid and ask by ask gave 2.0003/2.1639 — a bid ABOVE and
        // an ask BELOW what the market would give, tightened from both ends by roughly the EURUSD
        // spread. A tenant buying silver against a euro document paid over and selling received under,
        // on every gram, and the quote looked perfectly ordinary.
        var cross = Map()[CurrencyCode.XAG_EUR];
        var silver = Map()[CurrencyCode.XAG_USD];
        var euro = Map()[CurrencyCode.EUR_USD];

        var silverSpread = (silver.Ask - silver.Bid) / silver.Bid;
        var crossSpread = (cross.Ask - cross.Bid) / cross.Bid;

        Assert.True(crossSpread > silverSpread, "a cross carries both legs' spreads, never fewer");
        Assert.True(euro.Ask > euro.Bid);
    }

    [Fact]
    public void SilverInEuros_IsStampedWithItsStalerLeg()
    {
        // A cross is only as current as its oldest half. EURUSD in this capture is 05:40:36 against
        // silver's 05:41:03, so the derived row carries the euro timestamp — stamping it with the
        // fresher leg would hide a pair that has stopped moving behind one that has not.
        Assert.Equal(Map()[CurrencyCode.EUR_USD].RateDate, Map()[CurrencyCode.XAG_EUR].RateDate);
    }

    [Fact]
    public void EverySymbolTheProviderUsed_IsCarriedOntoTheRow()
    {
        // ExchangeRate.SourceSymbol exists because a rate from the wrong symbol looks exactly like a
        // rate from the right one, and the mapping is invisible in the table without it. Parse used to
        // discard the symbol, so the column was NULL on every row the only writer there is wrote.
        Assert.Equal("ALTIN", Map()[CurrencyCode.HAS_ALTIN].SourceSymbol);
        Assert.Equal("KULCEALTIN", Map()[CurrencyCode.GRAM_ALTIN].SourceSymbol);
        Assert.Equal("GUMTRY", Map()[CurrencyCode.GUMUS_TL].SourceSymbol);
        Assert.Equal("AYAR22", Map()[CurrencyCode.AYAR_22].SourceSymbol);
        // A derived cross names both legs — there is no single symbol it came from.
        Assert.Equal("GUMUSD/EURUSD", Map()[CurrencyCode.XAG_EUR].SourceSymbol);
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
    public void AMappedSymbolQuotedAtZero_IsDroppedRatherThanPricedAtNothing()
    {
        // The provider zeroes a symbol it has no data for — including one this file maps. Stored, it
        // would price every gram of gold at nothing, and a seller who does not look sells at that.
        const string zeroed = """
            {"data":{"data":[
              {"symbol":"ALTIN","category":"MADEN","bid":0,"ask":0,"timestamp":"2026-05-22T05:41:03.981Z"}
            ]}}
            """;

        Assert.Empty(HaremFeedMapper.Parse(zeroed));
    }

    [Fact]
    public void JewelryTiers_MapToTheirOwnGramAltinCode_NotScrap()
    {
        // AYAR22 and AYAR14 price finished jewelry, quoted directly — a third and fourth gram-gold
        // retail tier alongside 24-karat GRAM_ALTIN, no fineness multiplier applied. What a tenant pays
        // for scrap is a different question and still stays the counter's own milyem.
        var rates = Map();

        Assert.Equal(6028.55m, rates[CurrencyCode.AYAR_22].Bid);
        Assert.Equal(6313.75m, rates[CurrencyCode.AYAR_22].Ask);
        Assert.Equal(3621.11m, rates[CurrencyCode.AYAR_14].Bid);
        Assert.Equal(4833.62m, rates[CurrencyCode.AYAR_14].Ask);
    }

    [Fact]
    public void EveryCoinSymbolListedHere_IsOneTheCaptureCarries()
    {
        // The list is worth only what its spelling is worth: a symbol the provider never sends would sit
        // in it proving nothing, which is how "GREMESE" spelled the enum's way would have gone unnoticed.
        Assert.All(
            CoinSymbols,
            symbol =>
                Assert.True(
                    Payload.Contains($"\"symbol\":\"{symbol}\"", StringComparison.Ordinal),
                    $"The capture sends no {symbol} — a symbol spelled wrong here allows nothing and hides nothing."
                )
        );
    }

    [Fact]
    public void CoinQuotes_TheFeedStillSends_AreIgnored()
    {
        // A sarrafiye is valued from the tenant's has multipliers at the has altın rate, so the feed's
        // lira-per-piece coin quotes — the plain symbols and their DS_ restatements — reach no row.
        // Ignored, not refused: the rest of the payload still maps.
        var quotes = HaremFeedMapper.Parse(Payload);
        var coins = EveryCoinSymbol();

        Assert.All(
            quotes,
            q => Assert.False(coins.Contains(q.SourceSymbol), $"{q.SourceSymbol} reached {q.CurrencyCode}")
        );
        Assert.DoesNotContain(quotes, q => q.Bid is 10690m or 220027m or 9999m or 1.613m || q.Ask == 135m);
        Assert.Equal(6627.34m, Map()[CurrencyCode.HAS_ALTIN].Bid);
    }

    [Fact]
    public void APayloadOfNothingButCoins_YieldsNothing()
    {
        // Every coin symbol at once, the renamed ones included, and nothing else in the payload: a
        // symbol added to either list above is covered here without a test of its own.
        var rows = EveryCoinSymbol()
            .Select(symbol =>
                $$"""
                    {"symbol":"{{symbol}}","category":"SARRAFIYE","bid":10690,"ask":10806,"timestamp":"2026-05-22T02:41:04.142Z"}
                    """
            );

        var payload = """{"data":{"data":[""" + string.Join(',', rows) + """]}}""";

        Assert.Empty(HaremFeedMapper.Parse(payload));
    }

    [Fact]
    public void EveryCurrencyCode_IsAccountedFor()
    {
        // A symbol nobody maps reads downstream as a provider outage rather than a gap in this file.
        //
        // GRAM_USD/GRAM_EUR are the deliberate exception: this direct Harem Altın capture carries no
        // kilo-scale bar quote in dollars or euros at all (checked — the sample has no *KG/*PURE
        // symbol beyond gram-has USDPURE/PAREUR). Those two codes are written by the separate SQL-view
        // writer described in docs/exchange-rates/EXCHANGE-RATE-CONTRACT.md, which reads a different
        // aggregator feed (galaxy2's USDKG/EURKG) that this JSON shape has no equivalent of.
        var mapped = Map().Keys.ToHashSet();
        var exempt = new HashSet<CurrencyCode> { CurrencyCode.GRAM_USD, CurrencyCode.GRAM_EUR };

        Assert.DoesNotContain(Enum.GetValues<CurrencyCode>(), c => !mapped.Contains(c) && !exempt.Contains(c));
    }

    [Fact]
    public void TheSourceTimestampIsCarried()
    {
        // RateDate is when the market moved; QueryDate is when we looked. Collapsing them loses the
        // only evidence that a provider has gone quiet while still answering.
        Assert.Equal(
            DateTimeOffset.Parse("2026-05-22T05:41:03.981Z", System.Globalization.CultureInfo.InvariantCulture),
            Map()[CurrencyCode.HAS_ALTIN].RateDate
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
