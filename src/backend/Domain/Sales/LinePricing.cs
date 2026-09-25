using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Domain.Sales;

/// <summary>
/// Which half of a line's price the counter actually agreed.
/// </summary>
/// <remarks>
/// <para>A jeweler settles a line one of two ways — "gramını 3.850'den" or "bu partiye 10.000" — and
/// the other figure is arithmetic he never said out loud. Both are ordinary; neither is a special
/// case of the other.</para>
///
/// <para><b>The line has to know which one it was.</b> Storing only the unit price and multiplying it
/// back is lossless in the first case and lossy in the second: $250 for 10.301 ₺ is 0,024269… a lira,
/// which a four-decimal price flattens to 0,0243 and multiplies back to $250,31. The cent does not
/// vanish quietly either — the basket hands the remainder to whatever line is filled next, so a cash
/// line the seller entered as a round figure lands on the fiş a cent off.</para>
/// </remarks>
public enum PriceBasis
{
    /// <summary>Lira per gram, per coin, per dollar. The line's total follows from it.</summary>
    PerUnit = 0,

    /// <summary>One price for the whole lot. The unit price follows from it, and is an explanation.</summary>
    Lot = 1,
}

/// <summary>
/// A line's money, fully resolved: how much of the thing, what one costs, and what the line comes to.
/// </summary>
/// <remarks>
/// <para><b>One place decides, so the three figures cannot disagree.</b> Every sale line used to spell
/// its own <c>Round(price × quantity)</c> — twice in <c>SaleDocumentItem</c>, once in
/// <c>SaleDocumentTender</c>, and again in the basket on the seller's phone. Four copies of one rule
/// is four chances to round differently, and the fiş is the document that has to add up.</para>
///
/// <para><b>Away from zero: the amount to the kuruş, the unit price to four decimals</b> —
/// <see cref="ValuationMath.RoundMoney"/> and <see cref="ValuationMath.RoundUnitPrice"/>. The unit price
/// is wider because it can be a kur: a lira priced in dollars is 0,0243, and two decimals made it 0,02.
/// Stated here and nowhere else in this file's neighbours.</para>
/// </remarks>
public readonly record struct LinePricing
{
    private LinePricing(decimal quantity, decimal unitPrice, decimal amount)
    {
        Quantity = quantity;
        UnitPrice = unitPrice;
        Amount = amount;
    }

    /// <summary>How many grams, coins or units of foreign cash the line covers.</summary>
    public decimal Quantity { get; }

    /// <summary>What one of them went for. Derived — and therefore approximate — on a <see cref="PriceBasis.Lot"/> line.</summary>
    public decimal UnitPrice { get; }

    /// <summary>What the line comes to, and what it settles of the fiş.</summary>
    public decimal Amount { get; }

    /// <summary>
    /// Resolves the two figures the counter did not say from the one it did.
    /// </summary>
    /// <param name="price">
    /// The figure the seller entered: a unit price under <see cref="PriceBasis.PerUnit"/>, the whole
    /// line's money under <see cref="PriceBasis.Lot"/>. One number, because the caller states the
    /// basis — sending both would invite a client to claim a total its own unit price disagrees with,
    /// and the server would need a tolerance rule to police a contradiction it never had to accept.
    /// </param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="quantity"/> is zero or negative.</exception>
    public static LinePricing Of(PriceBasis basis, decimal quantity, decimal price)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(quantity);

        if (basis is PriceBasis.Lot)
        {
            var amount = ValuationMath.RoundMoney(price);

            return new LinePricing(quantity, ValuationMath.RoundUnitPrice(amount / quantity), amount);
        }

        var unitPrice = ValuationMath.RoundUnitPrice(price);

        return new LinePricing(quantity, unitPrice, ValuationMath.RoundMoney(unitPrice * quantity));
    }

    /// <summary>A single piece off the shelf, whose price is its own and whose quantity is never chosen.</summary>
    public static LinePricing ForOnePiece(decimal price) => Of(PriceBasis.PerUnit, 1m, price);
}
