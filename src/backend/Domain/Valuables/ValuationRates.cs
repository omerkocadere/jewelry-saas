using KuyumSmart.Domain.Products;

namespace KuyumSmart.Domain.Valuables;

/// <summary>
/// Resolves what a tenant's configuration means — the rates <see cref="ValuationMath"/> prices
/// against, and the hasa dönüşüm çarpanı every valuable is counted at — and says what happens when the
/// tenant has configured neither.
/// </summary>
/// <remarks>
/// <b>The fallback is the hallmark itself.</b> A tenant that has not set its rates must still be able
/// to take gold over the counter, and pricing metal at exactly what it is means the tenant makes no
/// margin but never accidentally buys at a loss. Inventing a default margin would be worse: the tenant
/// would pay less than the jeweler agreed, with nothing on screen saying why.
/// </remarks>
public static class ValuationRates
{
    /// <summary>
    /// The tenant's hasa dönüşüm çarpanı for every countable valuable — the table
    /// <see cref="ValuationBoard.FineConversions"/> is built from.
    /// </summary>
    /// <param name="gold">The tenant's gold rows by karat. A karat with no row is absent.</param>
    /// <param name="silverBars">The tenant's silver bar rows by hallmark. A hallmark with no row is absent.</param>
    /// <param name="coins">The whole minted-coin catalog, by id.</param>
    /// <param name="coinRates">The tenant's coin rows by coin id. A coin with no row is absent.</param>
    /// <remarks>
    /// <para><b>The one place every fallback is spent.</b> Three families the tenant keeps rows for, three
    /// sources for the multiplier, one answer per valuable: an unset karat counts at its hallmark,
    /// an unset coin at the catalog convention. A fourth, unbarcoded jewellery, has no rows at all and
    /// always counts at its hallmark. Resolved here rather than at the board's accessor so the arithmetic that
    /// reads the board decides nothing, and so "what does an unconfigured tenant count this at" is
    /// answered once instead of once per family.</para>
    ///
    /// <para><b>Every hallmark the market trades, whether or not the tenant has a row.</b> The closed
    /// sets are walked rather than the tenant's rows, which is what lets the board answer for a
    /// hallmark the tenant has never touched — and what makes an absent key mean "nothing can speak for
    /// this valuable" rather than "the tenant has not got round to it".</para>
    ///
    /// <para><b>Cash is not here.</b> A banknote's has is a price, not a çarpan — see
    /// <see cref="ValuationBoard.FineConversions"/>.</para>
    /// </remarks>
    public static IReadOnlyDictionary<ValuableRef, decimal> FineConversions(
        IReadOnlyDictionary<Karat, TenantGoldRate> gold,
        IReadOnlyDictionary<Karat, TenantSilverBarRate> silverBars,
        IReadOnlyDictionary<int, GoldCoin> coins,
        IReadOnlyDictionary<int, TenantCoinRate> coinRates
    )
    {
        var conversions = new Dictionary<ValuableRef, decimal>();

        foreach (var purity in KaratFineness.GoldKarats)
            conversions[ValuableRef.Gold(purity)] = CountedFineness(purity, gold.GetValueOrDefault(purity));

        foreach (var purity in KaratFineness.SilverBarKarats)
            conversions[ValuableRef.SilverBar(purity)] = CountedFineness(purity, silverBars.GetValueOrDefault(purity));

        foreach (var (id, coin) in coins)
            conversions[ValuableRef.Coin(id)] = CoinPureGoldGrams(coin, coinRates.GetValueOrDefault(id));

        // Unbarcoded jewellery counts at its hallmark, with no row of the tenant's to overrule it: the
        // tenant sets a çarpan for what it trades over the counter, and these goods are not traded
        // there. Their labour is not in the figure either — a drawer holds metal, and what the goods
        // were bought for is on the purchase.
        foreach (var purity in KaratFineness.AlloyedGoldKarats)
            conversions[ValuableRef.GoldJewelry(purity)] = purity.GetFineness();

        return conversions;
    }

    /// <summary>
    /// Fineness to price a gram of gold or of a silver bar at <paramref name="purity"/> against on the given
    /// <paramref name="side"/> — multiplied by the live has rate of its metal, this is the price — falling
    /// back to the hallmark when <paramref name="rate"/> is <c>null</c>.
    /// </summary>
    /// <remarks>
    /// One rule for both tables: the tenant's own milyem is the spread, so the market's bid and ask are never laid
    /// on top of it, which would charge the same spread twice.
    /// </remarks>
    public static decimal PayableFineness(Karat purity, IFinenessRate? rate, ValuationSide side) =>
        (rate, side) switch
        {
            (null, _) => purity.GetFineness(),
            (_, ValuationSide.Buy) => rate.BuyFineness,
            _ => rate.SellFineness,
        };

    /// <summary>
    /// Has grams a gram of gold or of a silver bar at <paramref name="purity"/> counts for — the tenant's hasa
    /// dönüşüm çarpanı, or the hallmark when it has set none.
    /// </summary>
    /// <remarks>
    /// The hallmark fallback, and the reason it is a fallback rather than a default: paid, charged and counted
    /// all coincide at the hallmark, so an unconfigured tenant's purchase earns exactly nothing instead of a
    /// margin the jeweler never chose.
    /// </remarks>
    public static decimal CountedFineness(Karat purity, IFinenessRate? rate) =>
        rate?.PureFineness ?? purity.GetFineness();

    /// <summary>
    /// Has grams one piece of <paramref name="coin"/> counts for — the tenant's own figure, or the
    /// catalog convention when it has set none.
    /// </summary>
    /// <remarks>
    /// The coin's counterpart to <see cref="CountedFineness"/>'s hallmark fallback, and the same
    /// reasoning: a tenant that has configured nothing trades at exactly what the market says a çeyrek
    /// is, which earns it nothing and costs it nothing.
    /// </remarks>
    public static decimal CoinPureGoldGrams(GoldCoin coin, TenantCoinRate? rate) =>
        rate?.PureGoldGrams ?? coin.PureGoldGrams;

    /// <summary>
    /// Has grams one piece of <paramref name="coin"/> is priced against on the given
    /// <paramref name="side"/> — multiplied by the has altın gram rate, this is the piece's price.
    /// </summary>
    public static decimal CoinPayablePureGoldGrams(GoldCoin coin, TenantCoinRate? rate, ValuationSide side) =>
        (rate, side) switch
        {
            (null, _) => coin.PureGoldGrams,
            (_, ValuationSide.Buy) => rate.BuyPureGoldGrams,
            _ => rate.SellPureGoldGrams,
        };

    /// <summary>A gram of has counts as a gram of has: the milyem every other figure on the board is a share of.</summary>
    public const decimal PureFineness = 1m;

    /// <summary>
    /// The milyem a gram of has altın is quoted at on the given <paramref name="side"/> — multiplied by the
    /// live has rate, this is the board's has line — falling back to the has itself when
    /// <paramref name="rate"/> is <c>null</c>.
    /// </summary>
    /// <remarks>
    /// The fallback is <see cref="PureFineness"/> on both sides, for the hallmark fallback's reason: a tenant
    /// that has set nothing quotes has at exactly what it is, earning nothing and giving nothing away.
    /// </remarks>
    public static decimal PureGoldPayableFineness(TenantPureGoldRate? rate, ValuationSide side) =>
        (rate, side) switch
        {
            (null, _) => PureFineness,
            (_, ValuationSide.Buy) => rate.BuyFineness,
            _ => rate.SellFineness,
        };

    /// <summary>
    /// The notes a tenant can put its own spread on: the ones the feed quotes against lira, in the order a
    /// sheet lists them.
    /// </summary>
    public static readonly IReadOnlyList<SettlementUnit> SpreadCurrencies = [SettlementUnit.USD, SettlementUnit.EUR];

    /// <summary>
    /// The one book a note's spread applies in. A tenant's trade in notes is against lira; a tenant that keeps
    /// its books in dollars or euros converts every note at the plain rate, so it has no spread to set and
    /// no note to put on a board.
    /// </summary>
    public const DisplayCurrency SpreadQuoteCurrency = DisplayCurrency.TRY;

    /// <summary>The kur a foreign note changes hands at against lira, on the tenant's side of the trade.</summary>
    /// <remarks>
    /// <para><b>Two market sides, not one.</b> Unlike gold, whose whole spread is the tenant's, a note has a
    /// market spread of its own: the tenant takes a dollar in at the bid and hands one out at the ask. Its
    /// margin goes on top of that side, never across the middle — quoting both sides off one figure is
    /// what put the same number on the buy and the sell tile.</para>
    ///
    /// <para><b>Null, never zero or negative:</b> a margin wider than the bid would pay the customer to
    /// hand the note over, and a tile reading 0 would give it away.</para>
    /// </remarks>
    public static decimal? CashPayableRate(decimal bid, decimal ask, TenantCurrencyRate? rate, ValuationSide side)
    {
        var kur = side == ValuationSide.Buy ? bid - (rate?.BuyMargin ?? 0m) : ask + (rate?.SellMargin ?? 0m);
        return kur > 0m ? kur : null;
    }

    /// <summary>
    /// The gold rows a tenant starts with: every karat present, all three figures at the hallmark, no margin
    /// baked in and ready to edit.
    /// </summary>
    /// <remarks>
    /// <para><b>Gold karats only.</b> A silver purity has no gold row — the one silver a drawer holds is a bar,
    /// which has its own — so a silver row here would be a setting that changes nothing.</para>
    ///
    /// <para><b>The has milyem starts at the hallmark too</b>, which is what makes an unconfigured
    /// tenant's purchase earn exactly nothing: paid, charged and counted all coincide, so the has
    /// difference a fiş reports is zero rather than a figure the jeweler never chose.</para>
    ///
    /// <para>Every karat rather than the common ones: a tenant that takes 8K in should not have to
    /// discover a missing row to find out it can.</para>
    /// </remarks>
    public static IEnumerable<TenantGoldRate> DefaultGoldRates() =>
        KaratFineness
            .GoldKarats.Order()
            .Select(purity => new TenantGoldRate
            {
                Purity = purity,
                BuyFineness = purity.GetFineness(),
                SellFineness = purity.GetFineness(),
                PureFineness = purity.GetFineness(),
            });

    /// <summary>
    /// The silver bar row a tenant starts with: all three figures at the hallmark, no margin baked in and ready
    /// to edit — for <see cref="DefaultGoldRates"/>' reason, a tenant that has set nothing trades a bar at exactly
    /// what it is made of.
    /// </summary>
    public static IEnumerable<TenantSilverBarRate> DefaultSilverBarRates() =>
        KaratFineness
            .SilverBarKarats.Order()
            .Select(purity => new TenantSilverBarRate
            {
                Purity = purity,
                BuyFineness = purity.GetFineness(),
                SellFineness = purity.GetFineness(),
                PureFineness = purity.GetFineness(),
            });
}
