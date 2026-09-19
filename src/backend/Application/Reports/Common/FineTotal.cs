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
/// every fiş in the shop.</para>
/// </remarks>
internal static class FineTotal
{
    /// <summary>
    /// The module's fine-gram precision, applied once to a sum of unrounded per-piece valuations.
    /// </summary>
    /// <param name="fineGrams">
    /// A <c>SUM</c> over rows whose has is <c>null</c> when nothing could value the piece.
    /// <c>NULL</c> — no row valued at all — is nought grams valued, which is what the total is; how many
    /// pieces could not be valued is reported on its own and is never an addend.
    /// </param>
    /// <remarks>
    /// <b>Once, at the end.</b> Every projection behind these reports leaves its rows unrounded precisely
    /// so this can be the only rounding between the shop and the screen — a thousand-piece case rounded
    /// per row would carry a thousand roundings into one headline.
    /// </remarks>
    public static decimal Of(decimal? fineGrams) => ValuationMath.RoundFineGrams(fineGrams ?? 0m);
}
