using KuyumSmart.Domain.Products;

namespace KuyumSmart.Domain.Valuables;

/// <summary>What a valuable is worth, and how much fine metal it carries.</summary>
/// <param name="UnitPrice">
/// Suggested price for one unit — per gram, per coin, or per unit of foreign currency. Rounded to the
/// minor unit because the operator sees it and may overwrite it. <b><c>null</c> when nothing quotes
/// this valuable</b>: sterling, a coin no provider carries, or any of them during an outage.
/// </param>
/// <param name="Amount">
/// <paramref name="UnitPrice"/> × quantity, in the display currency. What posts to a drawer and a
/// ledger. <c>null</c> whenever <paramref name="UnitPrice"/> is.
/// </param>
/// <param name="PureGoldGrams">
/// Fine metal that physically moved, at <b>nominal</b> fineness — not at whatever fineness was paid
/// for. Zero for cash. Never null: physics is known even when the price is not.
/// </param>
/// <param name="RateUsed">
/// The market figure the price came off — a gram rate for metal, the coin's own quote for a coin — or
/// <c>null</c> when there was none.
/// </param>
/// <remarks>
/// <b>Unquoted is null, deliberately not zero.</b> It used to be zero, which the POS then pre-filled
/// into the price field: a seller who did not look could hand over a çeyrek for nothing, and every
/// figure downstream added up. A nullable price makes the compiler ask each caller what it intends.
/// </remarks>
public sealed record ValuationResult(decimal? UnitPrice, decimal? Amount, decimal PureGoldGrams, decimal? RateUsed)
{
    /// <summary>Nothing quotes this valuable right now — the operator supplies the price.</summary>
    /// <param name="pureGoldGrams">
    /// Still known: a çeyrek carries its gold whether or not anyone will say what it costs.
    /// </param>
    public static ValuationResult Unquoted(decimal pureGoldGrams = 0m) => new(null, null, pureGoldGrams, null);

    /// <summary>True when a price came back and the caller may use it.</summary>
    public bool IsQuoted => UnitPrice is not null;
}

/// <summary>
/// Turns a quantity of a valuable into money and into fine metal.
/// </summary>
/// <remarks>
/// <para><b>What a shop pays for metal and what the metal is are two different numbers.</b> A
/// jeweler buys 22K scrap at around 890‰ rather than its 916‰ hallmark, and that gap is the margin.
/// Price the scrap at 916 and the shop buys at a loss; book the stock at 890 and the vault's has
/// total drifts below the metal actually in the drawer. Every method here keeps the two apart:
/// <see cref="ValuationResult.Amount"/> follows the payable rate, <see cref="ValuationResult.PureGoldGrams"/>
/// follows physics.</para>
///
/// <para>Pure arithmetic — no rate is fetched and no tenant is read. The service layer supplies the
/// gram rate, the payable fineness and the coin premium.</para>
/// </remarks>
public static class ValuationMath
{
    /// <summary>
    /// Converts a sum of money into the grams of fine metal it buys at the day's rate.
    /// </summary>
    /// <param name="money">
    /// Signed. A residual owed one way or the other keeps its direction through the conversion —
    /// dropping the sign here would turn a debt the shop owes into one it is owed, and the result is
    /// a perfectly valid number that nothing downstream can catch.
    /// </param>
    /// <param name="gramRate">Market price of one gram of fine metal, in that same money.</param>
    /// <remarks>
    /// <para>This is what lets a fiş leave a debt in grams rather than in lira — the ordinary way a
    /// gold sale is carried on account, because metal that moves is what both sides are exposed to.
    /// The rate is snapshotted alongside the result: once converted, the debt <b>is</b> grams, and
    /// re-deriving it from tomorrow's rate would silently restate what the two parties agreed.</para>
    ///
    /// <para>Rounded to three decimals, matching every other fine-gram figure. Weighing is two
    /// decimals; this is a product of a division and nobody put it on a scale.</para>
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">
    /// The rate is zero or negative. Dividing by it produces an infinity or a flipped debt, and a
    /// caller holding no usable rate must refuse the sale rather than guess one.
    /// </exception>
    public static decimal FineGramsOf(decimal money, decimal gramRate)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(gramRate);

        return Math.Round(money / gramRate, 3, MidpointRounding.AwayFromZero);
    }

    /// <summary>
    /// The module's fine-gram precision, applied to a figure no division produced.
    /// </summary>
    /// <remarks>
    /// <para>Beside <see cref="FineGramsOf"/> because it is the same decision — three decimals, away
    /// from zero — reached without a rate. A per-unit carrying cost times a quantity is the case: the
    /// drawer already holds the figure in has, so there is nothing to convert and only the product to
    /// round.</para>
    ///
    /// <para><b>The rounding happens on the product, never on the unit.</b> A lira is held at
    /// 0,0001398 has; rounded first it is 0,000 and fifty thousand of them are free.</para>
    /// </remarks>
    public static decimal RoundFineGrams(decimal fineGrams) =>
        Math.Round(fineGrams, 3, MidpointRounding.AwayFromZero);

    /// <summary>
    /// Values scrap (hurda) held by weight — gold or silver, priced per gram against the shop's own
    /// milyem.
    /// </summary>
    /// <param name="grams">Weight on the scale.</param>
    /// <param name="payableFineness">
    /// Fineness actually paid for — the tenant's buying or selling rate for this hallmark, or the
    /// hallmark itself when the shop has set none.
    /// </param>
    /// <param name="gramRate">
    /// Market price of one gram of fine metal <b>of this line's own metal</b>, in the display
    /// currency: the has rate for gold scrap, the silver rate for silver.
    /// </param>
    /// <param name="pureGoldGrams">
    /// Fine <b>gold</b> this line carries, from <see cref="PureMetal.GoldOf(ValuableRef, decimal, IReadOnlyDictionary{int, GoldCoin})"/>.
    /// Zero for silver.
    /// </param>
    /// <remarks>
    /// <para><b>The gold weight is supplied, never derived from the hallmark here.</b> It used to be
    /// <c>PureMetal.Grams(purity, grams)</c>, which converts a 925 mark just as happily as a 916 one
    /// — so 100 g of hurda gümüş came back as 92.5 g in a field named <c>PureGoldGrams</c>, and the
    /// shop's gold position grew by the whole silver drawer. Worse, the service already computed the
    /// right zero and then threw it away on the quoted path only, so the same request answered one
    /// way with a live silver rate and another way without one.</para>
    ///
    /// <para>Passing it in is what makes that impossible: one value, computed once by the caller that
    /// holds the <see cref="ValuableRef"/>, used on both paths. Same shape as <see cref="Coin"/>,
    /// which takes the coin's fine gold from the catalog for the same reason — price and metal are
    /// two independent facts and neither may be inferred from the other.</para>
    /// </remarks>
    public static ValuationResult Scrap(
        decimal grams,
        decimal payableFineness,
        decimal gramRate,
        decimal pureGoldGrams
    ) =>
        Line(
            unitPrice: payableFineness * gramRate,
            quantity: grams,
            pureGrams: pureGoldGrams,
            rateUsed: gramRate
        );

    /// <summary>
    /// Values stamped bullion off the market's own quote for that exact hallmark of bar.
    /// </summary>
    /// <param name="purity">
    /// One of <c>KaratFineness.GoldBarKarats</c> (24K/22K/14K) — the only hallmarks the market quotes
    /// a bar at. Used only to book <see cref="ValuationResult.PureGoldGrams"/>, at its plain hallmark:
    /// a bar and the scrap beside it are the same metal, and 24K is 995 for both. Plays no part in the
    /// price either way.
    /// </param>
    /// <param name="barGramRate">
    /// What the market pays or charges for one gram of bar <b>at this exact hallmark</b>, in the
    /// display currency — <c>CurrencyCode.GRAM_ALTIN</c> at 24K, <c>AYAR_22</c> at 22K, <c>AYAR_14</c>
    /// at 14K, converted if the document is not in lira.
    /// </param>
    /// <remarks>
    /// <para><b>Every supported hallmark comes out at exactly its own quote.</b> That is the point of
    /// this existing separately from <see cref="Metal"/>: the quote already <i>is</i> the price of a
    /// gram of bar at that hallmark, so multiplying it by a fineness — as pricing bullion off the has
    /// rate did, and as deriving 22K/14K from the 24K quote did next — invents a discount nobody agreed
    /// to. Three hallmarks, three independent market prices, no ratio between them.</para>
    ///
    /// <para><c>rateUsed</c> is the bar quote, not an implied has figure. It is what the seller sees
    /// on screen as "piyasa kuru", and the number they can recognise is the one the market published
    /// for that hallmark of bar.</para>
    /// </remarks>
    public static ValuationResult Bullion(Karat purity, decimal grams, decimal barGramRate) =>
        Line(
            unitPrice: barGramRate,
            quantity: grams,
            pureGrams: PureMetal.GoldGrams(purity, grams),
            rateUsed: barGramRate
        );

    /// <summary>
    /// Values minted coins (sarrafiye) off the market's own quote for them.
    /// </summary>
    /// <param name="pureGoldGramsPerCoin">Fine gold in one piece — <see cref="GoldCoin.PureGoldGrams"/>.</param>
    /// <param name="count">Number of pieces.</param>
    /// <param name="quotedPrice">
    /// What a provider quotes for one piece on this side of the trade: its bid when the shop is
    /// buying, its ask when selling.
    /// </param>
    /// <param name="marginPercent">
    /// How far outside that quote the shop trades, non-negative. Applied in the direction that widens
    /// the spread, which <paramref name="side"/> decides.
    /// </param>
    /// <remarks>
    /// <para><b>A coin's price is quoted, not derived.</b> A çeyrek does not cost what the gold in it
    /// costs — minting, recognisability and demand sit on top, and that gap moves on its own. Deriving
    /// the price from the coin's weight put the gremse 3% away from where it actually traded.</para>
    ///
    /// <para><paramref name="pureGoldGramsPerCoin"/> is still here and still comes from the catalog:
    /// it fixes the fine gold booked into a drawer, which is physics and has nothing to do with what
    /// the piece sells for. Price and metal move independently, and that is the point.</para>
    /// </remarks>
    public static ValuationResult Coin(
        decimal pureGoldGramsPerCoin,
        decimal count,
        decimal quotedPrice,
        decimal marginPercent,
        ValuationSide side
    ) =>
        Line(
            unitPrice: quotedPrice * (1 + (side == ValuationSide.Buy ? -marginPercent : marginPercent) / 100m),
            quantity: count,
            pureGrams: pureGoldGramsPerCoin * count,
            // The quote itself is the rate this line was priced off. Recording the gram gold rate
            // instead would name a number that took no part in the price.
            rateUsed: quotedPrice
        );

    /// <summary>
    /// Values silver bullion (gümüş külçe) at the quoted price of a gram of fine silver.
    /// </summary>
    /// <param name="grams">Weight on the scale.</param>
    /// <param name="gramRate">
    /// One side of the silver quote — <c>GUMUS_TL</c>, a gram of fine silver — in the display
    /// currency. The bid when the shop is buying, the ask when it is selling.
    /// </param>
    /// <remarks>
    /// <para><b>No fineness ratio, and no hallmark argument.</b> A silver bar exists at 999 only
    /// (<see cref="KaratFineness.SilverBarKarats"/>), which is the quote's own basis, so the bar
    /// lands on exactly the quoted price. Taking a purity here would be an invitation to multiply by
    /// a fineness — the arithmetic that cost about 27 lira a gram on gold before
    /// <see cref="Bullion"/> stopped doing it.</para>
    ///
    /// <para><c>PureGoldGrams</c> is zero: silver carries no gold, and a line that said otherwise
    /// would overstate the shop's gold position by the whole silver drawer. The fine-silver figure is
    /// the drawer's own, from <see cref="PureMetal.SilverOf"/>.</para>
    /// </remarks>
    public static ValuationResult SilverBullion(decimal grams, decimal gramRate) =>
        Line(unitPrice: gramRate, quantity: grams, pureGrams: 0m, rateUsed: gramRate);

    /// <summary>
    /// Values cash.
    /// </summary>
    /// <param name="amount">Face amount in its own currency.</param>
    /// <param name="rate">
    /// Value of one unit of that currency in the display currency; <c>1</c> when they are the same.
    /// Negotiated at the counter ("sana doları 41'den alayım") as often as it is quoted, which is why
    /// it arrives as an argument rather than a lookup.
    /// </param>
    public static ValuationResult Cash(decimal amount, decimal rate) =>
        Line(unitPrice: rate, quantity: amount, pureGrams: 0m, rateUsed: rate);

    /// <summary>
    /// Rounds the unit price first, then derives the amount from it.
    /// </summary>
    /// <remarks>
    /// The operator reads the unit price and may overwrite it, so the line has to check out as
    /// price × quantity. Deriving the amount from an unrounded intermediate instead prints a line
    /// whose own arithmetic does not add up.
    /// </remarks>
    private static ValuationResult Line(decimal unitPrice, decimal quantity, decimal pureGrams, decimal? rateUsed)
    {
        var rounded = Math.Round(unitPrice, 2, MidpointRounding.AwayFromZero);

        return new(rounded, Math.Round(rounded * quantity, 2, MidpointRounding.AwayFromZero), pureGrams, rateUsed);
    }
}
