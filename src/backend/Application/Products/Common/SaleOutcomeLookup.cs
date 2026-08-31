using KuyumSmart.Domain.Sales;

namespace KuyumSmart.Application.Products.Common;

/// <summary>
/// Reads the fiş a piece went out on, for the two queries that return a full product.
/// </summary>
/// <remarks>
/// Shared because both callers must ask the same question the same way. The detail screen and the
/// scan screen are the same card to a jeweler, and a lookup written twice would eventually answer
/// "which document owns this piece" twice differently — the cancelled-document rule below being
/// exactly the sort of clause one copy would lose.
/// </remarks>
internal static class SaleOutcomeLookup
{
    /// <summary>The latest completed fiş carrying <paramref name="productId"/>, with its sealed figures.</summary>
    /// <remarks>
    /// <para><b>Cancelled documents are skipped, not ranked below.</b> A cancelled fiş put the piece
    /// back on the shelf, so the document that still owns it is the latest <i>completed</i> one. A
    /// piece sold, returned and sold again has two, and the newest is the one the product's own sale
    /// stamp describes.</para>
    ///
    /// <para>Entered from the documents rather than the lines because <c>SaleDocumentItem</c> carries
    /// no navigation back to its document — and because the tenant filter lives on the document,
    /// which is what keeps this from reaching across tenants.</para>
    ///
    /// <para><b>Anonymous type, mapped after materialisation.</b> EF refuses to translate a record
    /// constructor assembled from both sides of a <c>SelectMany</c> and throws at runtime, where
    /// neither the build nor the linter can see it — the same trap
    /// <c>GetProfitReportQuery.TotalsAsync</c> records for aggregates.</para>
    /// </remarks>
    public static async Task<ProductSaleOutcomeDto?> SaleOutcomeAsync(
        this IApplicationDbContext context,
        int productId,
        CancellationToken cancellationToken
    )
    {
        var row = await context
            .SaleDocuments.Where(d => d.Status == SaleDocumentStatus.Completed)
            .SelectMany(
                d => d.Items.Where(i => i.ProductId == productId),
                (d, i) => new
                {
                    d.Id,
                    d.DocumentNo,
                    i.CostPureGoldGrams,
                    i.TargetPureGoldGrams,
                    i.RealizedPureGoldGrams,
                    i.ProfitPureGoldGrams,
                }
            )
            .OrderByDescending(r => r.Id)
            .FirstOrDefaultAsync(cancellationToken);

        return row is null
            ? null
            : new ProductSaleOutcomeDto(
                row.Id,
                row.DocumentNo,
                row.CostPureGoldGrams,
                row.TargetPureGoldGrams,
                row.RealizedPureGoldGrams,
                row.ProfitPureGoldGrams
            );
    }
}
