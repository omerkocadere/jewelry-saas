using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Sales;

namespace KuyumSmart.Application.Products.Common;

/// <summary>
/// The fiş a piece went out on, and the refusal it earns anything trying to take the piece back.
/// </summary>
/// <remarks>
/// <para><b>One rule, asked at three doors.</b> "Which document owns this piece" is asked by the
/// detail screen, by the scan screen, and — since a sold piece may only be handed back through the
/// door it left by — by <c>MarkAsAvailableCommand</c>. Written three times it would eventually be
/// answered three ways, and the clause each copy loses first is the cancelled one below.</para>
///
/// <para><b>The refusal lives here too</b>, in <see cref="CustodyRefusalAsync"/>. The edit form
/// cannot un-sell a piece at all (<c>ProductErrors.SaleStateNotEditable</c>), so "Müsait Yap" is the
/// only other way to ask.</para>
///
/// <para><b>Custody only.</b> What a fiş earned is a figure of the whole document — the has of
/// everything that came in less the has of everything that went out — and no single piece on it
/// owns a share of that. The piece's link is therefore the whole answer here, and it is one every
/// role may know.</para>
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
    /// which is what keeps this from reaching across tenants. The platform, which reads any shop's
    /// piece, reads its fiş across shops: the piece's id already names the one shop it belongs to.</para>
    /// </remarks>
    private static IQueryable<SaleDocument> Holding(IApplicationDbContext context, int productId) =>
        (context.DataScope.IsPlatform ? context.SaleDocuments.AcrossShops() : context.SaleDocuments).Where(d =>
            d.Status == SaleDocumentStatus.Completed && d.Items.Any(i => i.ProductId == productId)
        );

    /// <summary>Fills a sold piece's custody — the fiş that holds it.</summary>
    /// <remarks>
    /// <para><b>Not for a stranger.</b> The document is the shop's own fact; the scan endpoint gates
    /// this behind ownership before it ever asks, exactly as it gates the barcode and the seller's
    /// name.</para>
    ///
    /// <para>An unsold piece leaves it null and costs nothing, which is most of them.</para>
    /// </remarks>
    public static async Task FillSaleAsync(
        this IApplicationDbContext context,
        ProductDto dto,
        CancellationToken cancellationToken
    )
    {
        if (dto.State != ProductState.Sold)
            return;

        dto.SoldOnDocument = await context.HeldByAsync(dto.Id, cancellationToken);
    }

    /// <summary>
    /// Why this piece may not be taken back off the books, or <c>null</c> when it may.
    /// </summary>
    /// <remarks>
    /// <para><b>One rule, one message.</b> A piece that went out on a fiş comes back by cancelling that
    /// fiş — which also brings the money back out of the drawer and reverses the customer's ledger.
    /// "Müsait Yap" is the way to ask otherwise.</para>
    ///
    /// <para><b>Ask it after whatever check decides the caller may touch the piece at all</b>, never
    /// before: the refusal names the document, and someone with no business with the piece has no
    /// business with its fiş number either.</para>
    ///
    /// <para>Shaped as <c>Error?</c> rather than <c>Result</c> so a caller reads
    /// <c>is { } refusal</c>.</para>
    /// </remarks>
    public static async Task<Error?> CustodyRefusalAsync(
        this IApplicationDbContext context,
        int productId,
        CancellationToken cancellationToken
    ) =>
        await context.HeldByAsync(productId, cancellationToken) is { } fis
            ? ProductErrors.HeldBySaleDocument(fis.DocumentNo)
            : null;

    /// <summary>The fiş that holds this piece, or <c>null</c> when it went out loose.</summary>
    /// <remarks>
    /// Two columns and no join: this is asked on the way into a refusal and on every read of a sold
    /// product, and neither wants the document itself.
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
}
