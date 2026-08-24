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
    /// Values metal held by weight — scrap (hurda) or bullion (gram altın / külçe).
    /// </summary>
    /// <param name="purity">Hallmark purity. Fixes the fine metal booked into stock.</param>
    /// <param name="grams">Weight on the scale.</param>
    /// <param name="payableFineness">
    /// Fineness actually paid for. The tenant's buying rate for scrap; the hallmark itself for
    /// assayed bullion.
    /// </param>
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

    /// <param name="gramRate">Market price of one gram of fine metal, in the display currency.</param>
    public static ValuationResult Metal(Karat purity, decimal grams, decimal payableFineness, decimal gramRate) =>
        Line(
            unitPrice: payableFineness * gramRate,
            quantity: grams,
            pureGrams: PureMetal.Grams(purity, grams),
            rateUsed: gramRate
        );

    /// <summary>
    /// Values stamped bullion off the market's own quote for a bar.
    /// </summary>
    /// <param name="barGramRate">
    /// What the market pays or charges for one gram of <b>24-karat</b> bar, in the display currency —
    /// one side of <c>CurrencyCode.GRAM_ALTIN</c>, converted if the document is not in lira.
    /// </param>
    /// <remarks>
    /// <para><b>A 24-karat bar comes out at exactly the quote.</b> That is the point of this existing
    /// separately from <see cref="Metal"/>: the quote already <i>is</i> the price of a gram of bar, so
    /// multiplying it by a fineness — as pricing bullion off the has rate did — invents a discount
    /// nobody agreed to. The ratio below is 1 at 24 karat and says so by construction.</para>
    ///
    /// <para><b>Lower hallmarks scale by their share of fine gold.</b> The counter lets a bar be
    /// booked at any hallmark, and a 22-karat one holds 916⁄999 of what the quoted bar holds. Dividing
    /// by 24-karat's fineness first turns the quote back into the has-gram price it implies; the
    /// chosen hallmark is then applied to that.</para>
    ///
    /// <para><c>rateUsed</c> is the bar quote, not the implied has figure. It is what the seller sees
    /// on screen as "piyasa kuru", and the number they can recognise is the one the market published
    /// for a bar — the implied has rate is arithmetic nobody quoted.</para>
    /// </remarks>
    public static ValuationResult Bullion(Karat purity, decimal grams, decimal barGramRate) =>
        Line(
            unitPrice: purity.GetFineness() / KaratFineness.Karat24Fineness * barGramRate,
            quantity: grams,
            pureGrams: PureMetal.Grams(purity, grams),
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
