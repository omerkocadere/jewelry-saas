using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Application.Reports.Common;

/// <summary>
/// How both report responses turn a summed has out of SQL into the figure on the screen.
/// </summary>
/// <remarks>
/// <para>Here rather than on either handler for the reason <see cref="ReportWindows"/> is: the shelf side
/// and the sold side are read against each other all over the dashboard, so the rounding they agree on
/// is owned by neither of them. It was a private one-liner on each, and <c>Math.Round</c> — banker's
/// rounding — on a third handful of lines before that, which rounds a has ending in 5 the other way from
/// every fiş in the tenant.</para>
/// </remarks>
internal static class FineTotal
{
    /// <summary>
    /// The module's fine-gram precision, applied once at the end of a sum.
    /// </summary>
    /// <param name="fineGrams">
    /// A <c>SUM</c> over rows whose has is <c>null</c> when nothing could value the piece.
    /// <c>NULL</c> — no row valued at all — is nought grams valued, which is what the total is; how many
    /// pieces could not be valued is reported on its own and is never an addend.
    /// </param>
    /// <remarks>
    /// <para><b>Once, at the end — and it is the shelf side that needs it.</b> There a row is
    /// <c>net gram × (milyem + işçilik)</c> worked out in SQL (<c>StockValuation</c>) and runs to as many
    /// decimals as the multiplication produces, so rounding per row would carry a thousand roundings into
    /// one headline. This is the only rounding between that case and the screen.</para>
    ///
    /// <para><b>On the sold side it is a guard rather than a rounding.</b> Both seals are stored
    /// <c>decimal(12,3)</c> — <c>Product.SoldFineValue</c> and <c>SaleDocumentItem.FineValue</c> — so
    /// those rows arrive already at fine-gram precision and a sum of them is exact at it. Called anyway,
    /// by the same path: one function decides what a has total looks like, whatever the grain, and the
    /// sold side would otherwise be a place where nobody had to think about precision until a projection
    /// changed.</para>
    /// </remarks>
    public static decimal Of(decimal? fineGrams) => ValuationMath.RoundFineGrams(fineGrams ?? 0m);
}
