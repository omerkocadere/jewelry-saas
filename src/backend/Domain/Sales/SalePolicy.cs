namespace KuyumSmart.Domain.Sales;

/// <summary>What the shop is prepared to let this line close at.</summary>
public enum PriceVerdict
{
    /// <summary>Inside every limit. Nothing to say.</summary>
    Allowed = 0,

    /// <summary>The shop would lose metal on it. An owner may still mean it; staff may not.</summary>
    NeedsConfirmation = 1,

    /// <summary>Outside what this person may agree to on their own.</summary>
    Refused = 2,
}

/// <summary>
/// Two lines on every price, and who may cross which.
/// </summary>
/// <remarks>
/// <para><b>The yellow line is the shop's own figure</b> — the label on a piece going out, the standard
/// buying value on metal coming in — widened by <c>SellerLatitudePercent</c>. Crossing it gives up
/// margin, which is an owner's call and not a seller's. <b>The red line is the point where the trade
/// actually loses</b>: below what the piece cost, or above the fine metal a purchase carries. Nobody
/// crosses that without saying so out loud.</para>
///
/// <para><b>Why the yellow line is not simply "the cost".</b> Between the shop's standard and the
/// metal's own content the shop is giving up its refining allowance, not losing gold — and that gap
/// is exactly where haggling happens. Binding a seller to the cost instead would either stop every
/// negotiation or hand them the cost to reason with, and the cost is the one figure a seller must not
/// have: the screen it would appear on is the screen a customer can read.</para>
///
/// <para><b>The latitude is symmetric on purpose.</b> One number the seller can hold in their head —
/// "ten percent either way" — rather than two that have to be looked up, printed, and read over their
/// shoulder.</para>
///
/// <para>Pure arithmetic, no database and no user. Callers supply the two lines and say whether the
/// person asking is an owner; <c>SaleProfit</c> and <c>VaultPositionMath</c> keep the same shape.</para>
/// </remarks>
public static class SalePolicy
{
    /// <summary>
    /// Judges a piece leaving the shop: <paramref name="agreed"/> against its label, then its cost.
    /// </summary>
    /// <param name="agreed">What the counter settled on, in the document's money.</param>
    /// <param name="label">The shop's asking price. <c>null</c> when nothing priced it — a line with
    /// no label has no floor to be under, and inventing one would refuse a sale over a missing rate.</param>
    /// <param name="cost">What the piece cost the shop, same money. <c>null</c> when uncosted.</param>
    /// <param name="latitudePercent">How far under the label staff may go.</param>
    /// <param name="isOwner">True for <c>IsAnyAdmin</c>. An owner is bound by the red line alone.</param>
    public static PriceVerdict ForSale(
        decimal agreed,
        decimal? label,
        decimal? cost,
        decimal latitudePercent,
        bool isOwner
    )
    {
        if (cost is { } floor && agreed < floor)
            return isOwner ? PriceVerdict.NeedsConfirmation : PriceVerdict.Refused;

        if (!isOwner && label is { } asking && agreed < FloorUnder(asking, latitudePercent))
            return PriceVerdict.Refused;

        return PriceVerdict.Allowed;
    }

    /// <summary>
    /// Judges something taken in: <paramref name="agreed"/> against the shop's standard, then against
    /// the metal actually in it.
    /// </summary>
    /// <param name="standard">The shop's own buying value for the line. <c>null</c> when unquoted.</param>
    /// <param name="metalValue">
    /// What the line's fine metal is worth at the day's rate — the red line. <c>null</c> for a coin or
    /// a currency, whose worth is a market quote rather than a melt: paying over melt for a çeyrek is
    /// ordinary, and treating melt as a ceiling would refuse every coin the shop buys.
    /// </param>
    public static PriceVerdict ForPurchase(
        decimal agreed,
        decimal? standard,
        decimal? metalValue,
        decimal latitudePercent,
        bool isOwner
    )
    {
        if (metalValue is { } ceiling && agreed > ceiling)
            return isOwner ? PriceVerdict.NeedsConfirmation : PriceVerdict.Refused;

        if (!isOwner && standard is { } book && agreed > CeilingOver(book, latitudePercent))
            return PriceVerdict.Refused;

        return PriceVerdict.Allowed;
    }

    /// <summary>The least a seller may take for something priced at <paramref name="label"/>.</summary>
    /// <remarks>
    /// Rounded to the minor unit, and outward — down here, up in <see cref="CeilingOver"/> — so a
    /// figure the POS prints as the limit is a figure the server accepts. Rounding the other way
    /// leaves a kuruş that reads as allowed and is refused.
    /// </remarks>
    public static decimal FloorUnder(decimal label, decimal latitudePercent) =>
        Math.Floor(label * (1m - latitudePercent / 100m) * 100m) / 100m;

    /// <summary>The most a seller may pay for something the shop values at <paramref name="standard"/>.</summary>
    public static decimal CeilingOver(decimal standard, decimal latitudePercent) =>
        Math.Ceiling(standard * (1m + latitudePercent / 100m) * 100m) / 100m;
}
