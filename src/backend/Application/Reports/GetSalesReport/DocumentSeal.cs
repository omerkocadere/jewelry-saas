using KuyumSmart.Domain.Sales;

namespace KuyumSmart.Application.Reports.GetSalesReport;

/// <summary>
/// What a completed fiş sealed one sold piece at, in that fiş's own metal.
/// </summary>
/// <remarks>
/// <b>Init properties, and <see cref="DocumentSeal.PerProduct"/> must use object-initializer syntax.</b>
/// The same EF limitation <c>GetSalesReportQueryHandler.MeasuredSale</c> documents: a positional
/// constructor in the projection this record is built by leaves the whole left join untranslatable.
/// Verified against the emitted SQL, not reasoned about.
/// </remarks>
internal sealed class SealedHas
{
    public int ProductId { get; init; }

    /// <summary>
    /// <c>SaleDocumentItem.FineValue</c> — <c>null</c> when the fiş could not value the leg.
    /// </summary>
    public decimal? FineValue { get; init; }
}

/// <summary>
/// The has a fiş sealed on its own document, for the sales made before the product row carried one.
/// </summary>
/// <remarks>
/// <para><b>What this is for now.</b> Every sale from <c>Product.SoldFineValue</c> onwards seals the
/// figure on the product row itself, whichever door the piece left by, and the report reads it from
/// there. This subquery answers for the sales made before that column existed — a tenant's fiş history
/// is not restated with an estimate, so the documents stay the place it can be read from.</para>
///
/// <para><b>What it costs, which is not nothing.</b> It is a grouped aggregate over the tenant's whole
/// product-leg history — every <c>SaleDocumentItem</c> naming a product, joined to its document to reach
/// the tenant filter and the completed check, grouped by <c>ProductId</c>. Built once per handler call
/// and composed into every query <see cref="GetSalesReportQueryHandler.Measure"/> feeds: eight of them
/// for an unfiltered build (the monthly totals, four cross-tabs, the daily grain, the leaders and the
/// hourly strip), seven with a store filter, and one of those eight is the unbounded read over all
/// trading history. The join is <i>empty</i>, and the cost a rounding error, only for a tenant with no
/// completed fiş legs at all — a shop that has reset its trading history, or one that has only ever sold
/// from the product screen.</para>
///
/// <para><b>Why the seal and not <c>ProductCost</c>.</b> A gram-priced piece counts for
/// <c>net gram × (milyem + işçilik)</c>, which is what <c>FineValuation.OfProduct</c> put on the fiş leg
/// when the piece left the shop. Recomputing it from the card would let an edit made in June restate what
/// March's closed document earned — and the card is editable while the document is not. The shelf side of
/// the dashboard reads the card because the piece is still on the shelf; the sold side reads a seal
/// because the sale is over.</para>
///
/// <para><b>Completed documents only.</b> Cancelling a fiş returns its pieces to stock and clears their
/// sale stamp, so a cancelled leg belongs to no sale — but the leg row survives the cancellation, and a
/// piece sold again afterwards (on a new fiş, or from the product screen) would otherwise be valued at the
/// reversed document's figure.</para>
///
/// <para><b>Tenant scoping rides on the join.</b> <c>SaleDocumentItem</c> carries no <c>TenantId</c> and so
/// no global filter; <c>SaleDocument</c> carries both. Joining through the document is what keeps one
/// tenant's legs out of another's report, and is the reason this is a join rather than a bare
/// <c>Where</c> on the items.</para>
///
/// <para><b>Grouped, so the join cannot duplicate a sale.</b> At most one completed leg can name a given
/// piece, but the report counts rows as well as summing them: were that ever untrue, a plain join would
/// double the sale count too. Grouping makes the join one-to-at-most-one by construction rather than by
/// assumption — <c>MAX</c> over one row is that row, and the whole subquery collapses into a single
/// <c>LEFT JOIN</c> against a grouped derived table.</para>
/// </remarks>
internal static class DocumentSeal
{
    /// <summary>One row per piece a completed fiş has sold, carrying the has it was sealed at.</summary>
    public static IQueryable<SealedHas> PerProduct(IApplicationDbContext dbContext) =>
        dbContext
            .SaleDocumentItems.Where(i => i.ProductId != null)
            .Join(
                dbContext.SaleDocuments.Where(d => d.Status == SaleDocumentStatus.Completed),
                item => item.SaleDocumentId,
                document => document.Id,
                (item, _) => item
            )
            .GroupBy(item => item.ProductId!.Value)
            .Select(g => new SealedHas { ProductId = g.Key, FineValue = g.Max(item => item.FineValue) });
}
