using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Sales;

namespace KuyumSmart.Application.Products.Common;

/// <summary>
/// The fiş a piece went out on: which one holds it, and what it earned there.
/// </summary>
/// <remarks>
/// <para><b>One rule, asked at three doors.</b> "Which document owns this piece" is asked by the
/// detail screen, by the scan screen, and — since a sold piece may only be handed back through the
/// door it left by — by <c>MarkAsAvailableCommand</c>. Written three times it would eventually be
/// answered three ways, and the clause each copy loses first is the cancelled one below.</para>
///
/// <para><b>Two readers, because the two answers have different audiences.</b> Custody is a fact
/// every role may know; the money on the line is not. Keeping them apart is what lets the guard
/// refuse a seller by name without handing them the shop's margin.</para>
/// </remarks>
internal static class ProductSaleLookup
{
    /// <summary>
    /// The completed documents carrying <paramref name="productId"/>.
    /// </summary>
    /// <remarks>
    /// <para><b>Cancelled documents are skipped, not ranked below.</b> A cancelled fiş put the piece
    /// back on the shelf, so the document that still owns it is the latest <i>completed</i> one. A
    /// piece sold, returned and sold again has two, and the newest is the one the product's own sale
    /// stamp describes.</para>
    ///
    /// <para>Entered from the documents rather than the lines because <c>SaleDocumentItem</c> carries
    /// no navigation back to its document — and because the tenant filter lives on the document,
    /// which is what keeps this from reaching across tenants.</para>
    /// </remarks>
    private static IQueryable<SaleDocument> Holding(IApplicationDbContext context, int productId) =>
        context.SaleDocuments.Where(d =>
            d.Status == SaleDocumentStatus.Completed && d.Items.Any(i => i.ProductId == productId)
        );

    /// <summary>
    /// Fills a sold piece's custody, and its figures when <paramref name="showsEarnings"/>.
    /// </summary>
    /// <remarks>
    /// <para><b>One round trip, whoever is asking.</b> The outcome already names the document it was
    /// sealed on, so a caller who may see the money gets custody out of the same query; only the
    /// seller — the one the figures are withheld from — spends a read of their own, and it is the
    /// cheaper of the two. Asking both separately would put a second seek on the most-opened screen
    /// in the app for a fact one of them already returned.</para>
    ///
    /// <para><b>Not for a stranger.</b> Both answers are the shop's own facts; the scan endpoint gates
    /// this behind ownership before it ever asks, exactly as it gates the barcode and the seller's
    /// name.</para>
    ///
    /// <para>An unsold piece leaves both null and costs nothing, which is most of them.</para>
    /// </remarks>
    public static async Task FillSaleAsync(
        this IApplicationDbContext context,
        ProductDto dto,
        bool showsEarnings,
        CancellationToken cancellationToken
    )
    {
        if (dto.State != ProductState.Sold)
            return;

        if (!showsEarnings)
        {
            dto.SoldOnDocument = await context.HeldByAsync(dto.Id, cancellationToken);
            return;
        }

        dto.SaleOutcome = await SaleOutcomeAsync(context, dto.Id, cancellationToken);
        dto.SoldOnDocument =
            dto.SaleOutcome is { } outcome ? new SaleDocumentRefDto(outcome.DocumentId, outcome.DocumentNo) : null;
    }

    /// <summary>The fiş that holds this piece, or <c>null</c> when it went out loose.</summary>
    /// <remarks>
    /// Two columns and no join: this is asked on the way into a refusal and on every read of a sold
    /// product by a caller who may not see the figures, and neither wants the document itself.
    /// </remarks>
    public static Task<SaleDocumentRefDto?> HeldByAsync(
        this IApplicationDbContext context,
        int productId,
        CancellationToken cancellationToken
    ) =>
        Holding(context, productId)
            // Newest first, for the reason Holding gives: a piece sold, returned and sold again is
            // held by its latest completed fiş.
            .OrderByDescending(d => d.Id)
            .Select(d => new SaleDocumentRefDto(d.Id, d.DocumentNo))
            .FirstOrDefaultAsync(cancellationToken);

    /// <summary>What that fiş sealed for this piece, with its figures.</summary>
    /// <remarks>
    /// <para><b>Anonymous type, mapped after materialisation.</b> EF refuses to translate a record
    /// constructor assembled from both sides of a <c>SelectMany</c> and throws at runtime, where
    /// neither the build nor the linter can see it — the same trap
    /// <c>GetProfitReportQuery.TotalsAsync</c> records for aggregates.</para>
    /// </remarks>
    private static async Task<ProductSaleOutcomeDto?> SaleOutcomeAsync(
        IApplicationDbContext context,
        int productId,
        CancellationToken cancellationToken
    )
    {
        var row = await Holding(context, productId)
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
            // On the flattened rows rather than the documents: EF does not carry an ordering through
            // a SelectMany, so ordering above would translate and then quietly not apply. `Id` here
            // is still the document's — it is the one projected.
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
