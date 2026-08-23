using KuyumSmart.Domain.Products;

namespace KuyumSmart.Domain.Valuables;

/// <summary>What a valuable is worth, and how much fine metal it carries.</summary>
/// <param name="UnitPrice">
/// Agreed price for one unit — per gram, per coin, or per unit of foreign currency. Rounded to the
/// minor unit because the operator sees it and may overwrite it.
/// </param>
/// <param name="Amount">
/// <paramref name="UnitPrice"/> × quantity, in the display currency. What posts to a drawer and a
/// ledger.
/// </param>
/// <param name="PureGoldGrams">
/// Fine metal that physically moved, at <b>nominal</b> fineness — not at whatever fineness was paid
/// for. Zero for cash.
/// </param>
/// <param name="RateUsed">
/// The market rate the price was derived from, or <c>null</c> when the price was typed in rather
/// than quoted (a currency with no rate pair, or an operator override).
/// </param>
public sealed record ValuationResult(decimal UnitPrice, decimal Amount, decimal PureGoldGrams, decimal? RateUsed);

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
    /// Values minted coins (sarrafiye).
    /// </summary>
    /// <param name="pureGoldGramsPerCoin">Fine gold in one piece — <see cref="GoldCoin.PureGoldGrams"/>.</param>
    /// <param name="count">Number of pieces.</param>
    /// <param name="premiumPercent">
    /// Market premium over melt, as a percentage. Positive when selling above melt, negative when
    /// buying below it — the sign carries the side.
    /// </param>
    /// <param name="gramRate">Market price of one gram of fine gold, in the display currency.</param>
    /// <remarks>
    /// The premium is what the market pays for a minted piece. It is not extra metal, so it moves
    /// <see cref="ValuationResult.Amount"/> and never <see cref="ValuationResult.PureGoldGrams"/>.
    /// </remarks>
    public static ValuationResult Coin(
        decimal pureGoldGramsPerCoin,
        decimal count,
        decimal premiumPercent,
        decimal gramRate
    ) =>
        Line(
            unitPrice: pureGoldGramsPerCoin * gramRate * (1 + premiumPercent / 100m),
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
