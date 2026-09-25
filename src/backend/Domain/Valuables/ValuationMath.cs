using KuyumSmart.Domain.Products;

namespace KuyumSmart.Domain.Valuables;

/// <summary>What a valuable is worth, and how much fine metal it carries.</summary>
/// <param name="UnitPrice">
/// Suggested price for one unit — per gram, per coin, or per unit of foreign currency. Rounded because
/// the operator sees it and may overwrite it: to the minor unit for metal and coins, to
/// <see cref="ValuationMath.RoundUnitPrice"/>'s four decimals for a currency, whose unit price is a kur.
/// <b><c>null</c> when nothing quotes this valuable</b>: sterling, a coin no provider carries, or any of
/// them during an outage.
/// </param>
/// <param name="Amount">
/// <paramref name="UnitPrice"/> × quantity, in the display currency — the figure the counter is quoted,
/// and the shop's standard a fiş line's price is judged against. <c>null</c> whenever
/// <paramref name="UnitPrice"/> is.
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
    /// from zero — reached without a rate. A fineness times a weight is the case: the figure is already
    /// in has, so there is nothing to convert and only the product to round.</para>
    ///
    /// <para><b>The rounding happens on the product, never on the factor.</b> A milyem rounded before it
    /// is multiplied loses its fourth digit on every gram of the piece.</para>
    /// </remarks>
    public static decimal RoundFineGrams(decimal fineGrams) =>
        Math.Round(fineGrams, 3, MidpointRounding.AwayFromZero);

    /// <summary>
    /// Money's minor unit: two decimals, away from zero — the rounding the till mirrors with
    /// <c>roundAwayFromZero(x, 2)</c>.
    /// </summary>
    /// <remarks>
    /// One rule for every figure a customer or a ledger reads in money. Written per class it was four
    /// private copies, and a fifth that rounded to even would print a kuruş the counter never charged.
    /// </remarks>
    public static decimal RoundMoney(decimal amount) => Math.Round(amount, 2, MidpointRounding.AwayFromZero);

    /// <summary>
    /// A unit price's precision: four decimals, away from zero — the scale the ledger stores every rate
    /// at, and the till mirrors with <c>roundUnitPrice</c>.
    /// </summary>
    /// <remarks>
    /// <para><b>Wider than money, because a unit price can be a kur.</b> A dollar in lira reads fine at two
    /// decimals; a lira in dollars is 0,0243, which two decimals print as 0,02 — every lira taken on a
    /// dollar fiş counted 18% short. A gram or a coin priced in money is quoted to the kuruş and never
    /// reaches the extra places.</para>
    ///
    /// <para>The line's own total is still <see cref="RoundMoney"/>: price times quantity, rounded once to
    /// the kuruş.</para>
    /// </remarks>
    public static decimal RoundUnitPrice(decimal price) => Math.Round(price, 4, MidpointRounding.AwayFromZero);

    /// <summary>The sum, or <c>null</c> the moment one term cannot say what it was worth.</summary>
    /// <remarks>
    /// The fold every has total meets: one leg nobody can price makes the difference meaningless, not
    /// smaller by that leg, so an unknown term makes the total unknown rather than being read as zero.
    /// </remarks>
    public static decimal? SumOrNull(this IEnumerable<decimal?> terms)
    {
        var total = 0m;

        foreach (var term in terms)
        {
            if (term is not { } value)
                return null;

            total += value;
        }

        return total;
    }

    /// <summary>
    /// Values scrap gold (hurda) held by weight, priced per gram against the shop's own milyem.
    /// </summary>
    /// <param name="grams">Weight on the scale.</param>
    /// <param name="payableFineness">
    /// Fineness actually paid for — the tenant's buying or selling rate for this hallmark, or the
    /// hallmark itself when the shop has set none.
    /// </param>
    /// <param name="gramRate">Market price of one gram of fine gold — the has rate — in the display currency.</param>
    /// <param name="pureGoldGrams">
    /// Fine gold this line carries, from <see cref="PureMetal.GoldOf(ValuableRef, decimal, IReadOnlyDictionary{int, GoldCoin})"/>.
    /// </param>
    /// <remarks>
    /// <para><b>The gold weight is supplied, never derived from the hallmark here.</b> The service
    /// books the same figure on its unquoted path, where there is no price to compute, and a request
    /// must not report different metal depending on whether the rate feed happened to be up. Passed
    /// in, it is one value, computed once by the caller that holds the <see cref="ValuableRef"/> and
    /// used on both paths.</para>
    ///
    /// <para>Same shape as <see cref="Coin"/>, which takes the coin's fine gold from the catalog for
    /// the same reason — price and metal are two independent facts and neither may be inferred from
    /// the other.</para>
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
    /// Values stamped bullion (külçe) held by weight, priced per gram against the shop's own milyem.
    /// </summary>
    /// <param name="grams">Weight on the scale.</param>
    /// <param name="payableFineness">
    /// Fineness actually paid for — the tenant's alış or satış milyemi for this hallmark of bar, or the
    /// hallmark itself when the shop has set none. May pass 1: a certified bar trades above its metal.
    /// </param>
    /// <param name="gramRate">
    /// Live price of one gram of the bar's fine metal — has altın for a gold bar, has gümüş for a
    /// silver one — in the display currency.
    /// </param>
    /// <param name="pureGoldGrams">
    /// Fine gold this line carries: the hallmark's share of the weight for a gold bar, zero for silver,
    /// which carries none — a silver line that said otherwise would overstate the shop's gold position
    /// by the whole silver drawer.
    /// </param>
    /// <remarks>
    /// <para><b>The shape of <see cref="Scrap"/>, and deliberately so.</b> The shop trades a bar against
    /// the live has kur like everything else it holds, and its spread on a bar is its own two milyem —
    /// not a bar quote it has no say in. A separate method rather than <see cref="Scrap"/> itself only
    /// because the two are different valuables with different rows, and a reader following a bar should
    /// not land in a docblock about hurda.</para>
    ///
    /// <para><c>PureGoldGrams</c> answers in gold only. What a silver bar counts for in has gümüş is
    /// <see cref="FineValuation.Of"/>, on the shop's own board.</para>
    /// </remarks>
    public static ValuationResult Bullion(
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
    /// Values minted coins (sarrafiye) off the shop's own has multiplier for the piece.
    /// </summary>
    /// <param name="pureGoldGramsPerCoin">
    /// Has grams one piece counts for — the tenant's has çarpanı, or the catalog convention when it has
    /// set none. Books the drawer, and takes no part in the price.
    /// </param>
    /// <param name="payablePureGoldGramsPerCoin">
    /// Has grams one piece is priced against on this side: the alış çarpanı when the shop is buying,
    /// the satış çarpanı when it is selling.
    /// </param>
    /// <param name="count">Number of pieces.</param>
    /// <param name="gramRate">Market price of one gram of fine gold — the has rate — in the display currency.</param>
    /// <remarks>
    /// <para><b>A sarraf quotes coins in has, not in lira.</b> A çeyrek is "1,605 has", bought at 1,585
    /// and sold at 1,625, and the price is whatever that many grams cost today. Reading a provider's
    /// lira quote for the piece instead meant the shop could not price a coin nobody quoted — reşat,
    /// hamit, anything it added itself — and could not price any coin at all during an outage.</para>
    ///
    /// <para><b>Exactly the shape of <see cref="Scrap"/>, and for the same reason.</b> One figure prices
    /// the line and a different one books the metal, so the shop's margin never becomes gold in a
    /// drawer and the drawer never quietly pays for the margin.</para>
    /// </remarks>
    public static ValuationResult Coin(
        decimal pureGoldGramsPerCoin,
        decimal payablePureGoldGramsPerCoin,
        decimal count,
        decimal gramRate
    ) =>
        Line(
            unitPrice: payablePureGoldGramsPerCoin * gramRate,
            quantity: count,
            pureGrams: pureGoldGramsPerCoin * count,
            rateUsed: gramRate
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
    /// <remarks>
    /// Not through <see cref="Line"/>: its kuruş is the precision of a price per gram, and this price is a
    /// kur. Rounded there, a lira on a dollar fiş quoted $0,02 instead of $0,0243 and 10.000 ₺ went on it
    /// as $200 — so it keeps <see cref="RoundUnitPrice"/>'s four decimals, and the amount still derives
    /// from the figure the operator reads.
    /// </remarks>
    public static ValuationResult Cash(decimal amount, decimal rate)
    {
        var unitPrice = RoundUnitPrice(rate);

        return new(unitPrice, RoundMoney(unitPrice * amount), 0m, rate);
    }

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
        var rounded = RoundMoney(unitPrice);

        return new(rounded, RoundMoney(rounded * quantity), pureGrams, rateUsed);
    }
}
