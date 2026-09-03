using KuyumSmart.Domain.Sales;

namespace KuyumSmart.Application.Products.Common;

/// <summary>
/// What a sold piece actually earned, and the fiş that says so.
/// </summary>
/// <remarks>
/// <para><b>Joined, never stamped onto the product.</b> <c>Product.MarkSold</c> snapshots the price,
/// the seller and the date because those have to survive the document being read by someone with no
/// access to it. These figures are different: they are sealed on the sale line at completion and the
/// line is their only home, so a second copy would be a number that drifts out of step with the
/// document it claims to summarise.</para>
///
/// <para><b>The sale's arithmetic, not today's.</b> <c>ProductDto.CostPureGoldGrams</c> is recomputed
/// on every read against the current rate and the current margin; for a silver or fixed-cost piece the
/// two legitimately differ, and for any piece whose margin was edited after the sale they differ too.
/// What the shop earned is answered by the day it sold.</para>
/// </remarks>
/// <param name="DocumentNo">The human-facing number, so the link reads as the fiş the counter knows.</param>
/// <param name="TargetVariance">
/// <c>Profit − (Target − Cost)</c>: what the piece earned, against what its label was set to earn.
/// Negative means it went out under that label — signed the way the rest of the app signs things, so
/// the screen colours it by the ordinary rule rather than an inverted one. Stated here rather than left
/// to the client because all three of its terms are nullable and the subtraction has one right answer
/// for a line that was never costed: <c>null</c>, not zero.
/// </param>
public sealed record ProductSaleOutcomeDto(
    int DocumentId,
    string DocumentNo,
    decimal? CostPureGoldGrams,
    decimal? TargetPureGoldGrams,
    decimal? RealizedPureGoldGrams,
    decimal? ProfitPureGoldGrams
)
{
    public decimal? TargetVariance =>
        TargetPureGoldGrams is { } target && CostPureGoldGrams is { } cost && ProfitPureGoldGrams is { } profit
            ? SaleProfitMath.TargetVariance(cost, target, profit)
            : null;
}
