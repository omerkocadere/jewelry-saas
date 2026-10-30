using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Domain.Sales;

/// <summary>What the tenant is prepared to let this line close at.</summary>
public enum PriceVerdict
{
    /// <summary>Inside every limit. Nothing to say.</summary>
    Allowed = 0,

    /// <summary>The tenant would lose metal on it. An owner may still mean it; staff may not.</summary>
    NeedsConfirmation = 1,

    /// <summary>Outside what this person may agree to on their own.</summary>
    Refused = 2,
}

/// <summary>A verdict, and the line the price was measured against.</summary>
/// <param name="Limit">
/// The figure to quote back at the counter, or <c>null</c> to refuse without one.
///
/// <para><b>Never the cost, and that is the whole reason this is nullable.</b> Both refusals below
/// have two lines to trip over, and only one of them is the seller's own: the latitude line is
/// <c>label × (1 − latitude)</c>, which the POS already prints and the counter can work out from what
/// is on its own screen — naming it discloses nothing. The other is the cost, and naming <i>that</i>
/// hands a seller the single number the whole redaction exists to withhold. So the limit travels only
/// when the seller's own line is the binding one; below the cost, the answer is silence.</para>
///
/// <para><b>Why quote it at all.</b> The tenant's floor moves with the metal, because the margin it
/// protects is measured in metal — so a piece scanned at one gold price and rung up at another has a
/// floor the counter's screen no longer matches. That is the screen being a snapshot rather than the
/// server being wrong, and the seller should not have to guess the difference by retyping.</para>
/// </param>
public readonly record struct PriceRuling(PriceVerdict Verdict, decimal? Limit)
{
    /// <summary>Inside every limit. Nothing to say and nothing to quote.</summary>
    public static PriceRuling Allowed => new(PriceVerdict.Allowed, null);

    /// <summary>
    /// The red line this price actually crossed — the cost of a piece, the metal inside a purchase.
    /// </summary>
    /// <remarks>
    /// <para><b>The cost, and that is why it is not <see cref="Limit"/>.</b> The rule above holds: the
    /// quoted limit never carries the cost, because a seller reads it off a screen a customer can read
    /// too. This field carries it, and is safe for the one reason that field is not — it is written by
    /// <see cref="NeedsConfirmation"/> alone, and both policies below reach that verdict only when
    /// <c>isOwner</c>. Staff are refused first, with a different verdict and nothing on it.</para>
    ///
    /// <para><b>Why carry it at all.</b> "Bu satır mağazanın zararına" is not a question anybody can
    /// answer — the owner overruling it needs to know whether they are giving up five lira or five
    /// thousand. The two figures that answer it are in hand at the moment of the verdict and were
    /// being thrown away; <c>Crossed</c> against what the counter agreed is the whole of the loss.</para>
    /// </remarks>
    public decimal? Crossed { get; private init; }

    /// <summary>
    /// The tenant would lose on this line, and only an owner is ever told so.
    /// </summary>
    /// <param name="crossed">The line the price fell the wrong side of — the cost, or the metal.</param>
    public static PriceRuling NeedsConfirmation(decimal crossed) =>
        new(PriceVerdict.NeedsConfirmation, null) { Crossed = crossed };
}

/// <summary>
/// Two lines on every price, and who may cross which.
/// </summary>
/// <remarks>
/// <para><b>The yellow line is the tenant's own figure</b> — the label on a piece going out, the standard
/// buying value on metal coming in — widened by <c>SellerLatitudePercent</c>. Crossing it gives up
/// margin, which is an owner's call and not a seller's. <b>The red line is the point where the trade
/// actually loses</b>: below what the piece cost, or above the fine metal a purchase carries. Nobody
/// crosses that without saying so out loud.</para>
///
/// <para><b>Why the yellow line is not simply "the cost".</b> Between the tenant's standard and the
/// metal's own content the tenant is giving up its refining allowance, not losing gold — and that gap
/// is exactly where haggling happens. Binding a seller to the cost instead would either stop every
/// negotiation or hand them the cost to reason with, and the cost is the one figure a seller must not
/// have: the screen it would appear on is the screen a customer can read.</para>
///
/// <para><b>The latitude is symmetric on purpose.</b> One number the seller can hold in their head —
/// "ten percent either way" — rather than two that have to be looked up, printed, and read over their
/// shoulder.</para>
///
/// <para>Pure arithmetic, no database and no user. Callers supply the two lines and say whether the
/// person asking is an owner; <c>SaleProfit</c> keeps the same shape.</para>
/// </remarks>
public static class SalePolicy
{
    /// <summary>
    /// Judges a piece on its way out: <paramref name="agreed"/> against its label, then its cost.
    /// </summary>
    /// <param name="agreed">What the counter settled on, in the document's money.</param>
    /// <param name="label">The tenant's asking price. <c>null</c> when nothing priced it — a line with
    /// no label has no floor to be under, and inventing one would refuse a sale over a missing rate.</param>
    /// <param name="cost">What the piece cost the tenant, same money. <c>null</c> when uncosted.</param>
    /// <param name="latitudePercent">How far under the label staff may go.</param>
    /// <param name="isOwner">True for <c>IsAnyAdmin</c>. An owner is bound by the red line alone.</param>
    /// <remarks>
    /// <b>The red line is judged in money.</b> A zero-margin piece is labelled with its cost rounded to the
    /// kuruş, so at its own label it sat under the full-precision cost by whatever the rounding dropped —
    /// ₺0,0024 on a ₺16.301,3624 piece — and an owner was asked to confirm a loss nobody made while staff
    /// were refused outright. A fraction of a kuruş is a loss nobody can pay, so the cost is rounded by
    /// <see cref="ValuationMath.RoundMoney"/> once, and the price is under it only by a kuruş or more.
    /// That one figure is also what <see cref="PriceRuling.Crossed"/> carries, so the "Maliyet" an owner
    /// reads is a money figure.
    /// </remarks>
    public static PriceRuling ForSale(
        decimal agreed,
        decimal? label,
        decimal? cost,
        decimal latitudePercent,
        bool isOwner
    )
    {
        // The seller's own line, worked out first because both refusals below have to know whether it
        // is the binding one. An owner has none — they answer to the red line alone.
        var floor = !isOwner && label is { } asking ? FloorUnder(asking, latitudePercent) : (decimal?)null;

        // The red line in money, rounded here and nowhere else: the comparison, the figure an owner is
        // asked about and the test of which line binds all read this one value.
        var costInMoney = cost is { } fullCost ? ValuationMath.RoundMoney(fullCost) : (decimal?)null;

        if (costInMoney is { } red && agreed < red)
        {
            if (isOwner)
                return PriceRuling.NeedsConfirmation(red);

            // Below the cost, the higher of the two lines is what actually binds. Quote it only when
            // that is the latitude floor; when the cost is higher, the figure to quote would be the
            // cost, and a comparison against `null` is false, so an unpriced line stays silent too.
            return new(PriceVerdict.Refused, floor >= red ? floor : null);
        }

        if (floor is { } yellow && agreed < yellow)
            return new(PriceVerdict.Refused, yellow);

        return PriceRuling.Allowed;
    }

    /// <summary>
    /// Judges something taken in: <paramref name="agreed"/> against the tenant's standard, then against
    /// the metal actually in it.
    /// </summary>
    /// <param name="standard">The tenant's own buying value for the line. <c>null</c> when unquoted.</param>
    /// <param name="metalValue">
    /// What the line's fine metal is worth at the day's rate — the red line. <c>null</c> for a coin or
    /// a currency, whose worth is a market quote rather than a melt: paying over melt for a çeyrek is
    /// ordinary, and treating melt as a ceiling would refuse every coin the tenant buys.
    /// </param>
    /// <remarks>
    /// Mirrored: the metal's worth is rounded to the kuruş by <see cref="ValuationMath.RoundMoney"/> before
    /// the price is measured against it, so a purchase is over it only by a kuruş or more — see
    /// <see cref="ForSale"/> for why a fraction of a kuruş is not a loss.
    /// </remarks>
    public static PriceRuling ForPurchase(
        decimal agreed,
        decimal? standard,
        decimal? metalValue,
        decimal latitudePercent,
        bool isOwner
    )
    {
        var ceiling = !isOwner && standard is { } book ? CeilingOver(book, latitudePercent) : (decimal?)null;

        // Mirrored: the metal's worth in money, rounded once for all three readers below.
        var meltInMoney = metalValue is { } melt ? ValuationMath.RoundMoney(melt) : (decimal?)null;

        if (meltInMoney is { } red && agreed > red)
        {
            if (isOwner)
                return PriceRuling.NeedsConfirmation(red);

            // Mirrored: buying, the binding line is the LOWER of the two.
            return new(PriceVerdict.Refused, ceiling <= red ? ceiling : null);
        }

        if (ceiling is { } yellow && agreed > yellow)
            return new(PriceVerdict.Refused, yellow);

        return PriceRuling.Allowed;
    }

    /// <summary>The least a seller may take for something priced at <paramref name="label"/>.</summary>
    /// <remarks>
    /// <para>Rounded to the minor unit, and outward — down here, up in <see cref="CeilingOver"/> — so a
    /// figure the POS prints as the limit is a figure the server accepts. Rounding the other way
    /// leaves a kuruş that reads as allowed and is refused.</para>
    ///
    /// <para>That holds only while both sides start from one label, and the POS starts from the one it
    /// printed. So <paramref name="label"/> is the money figure, to the kuruş —
    /// <see cref="PriceLines.ForProduct"/> rounds a piece's, and a valuable's standard is rounded where it
    /// is valued.</para>
    /// </remarks>
    public static decimal FloorUnder(decimal label, decimal latitudePercent) =>
        Math.Floor(label * (1m - latitudePercent / 100m) * 100m) / 100m;

    /// <summary>The most a seller may pay for something the tenant values at <paramref name="standard"/>.</summary>
    public static decimal CeilingOver(decimal standard, decimal latitudePercent) =>
        Math.Ceiling(standard * (1m + latitudePercent / 100m) * 100m) / 100m;
}
