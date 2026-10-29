using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Sales;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Application.Reports.Common;

/// <summary>
/// One sale as a query sees it: a goods line, the fiş it is on, and the card of the piece it sold.
/// </summary>
/// <remarks>
/// Init properties written with an object initializer, for the reason given on
/// <c>GetSalesReportQueryHandler.MeasuredSale</c>: EF resolves a later <c>Select</c> or <c>GroupBy</c>
/// back through a <c>MemberInit</c>, and cannot through a constructor call.
/// </remarks>
internal sealed class SoldLine
{
    public SaleDocument Fis { get; init; } = null!;

    public SaleDocumentItem Line { get; init; } = null!;

    /// <summary>The product card — <c>null</c> for a valuable out of the drawer, which has none.</summary>
    public Product? Card { get; init; }

    /// <summary>
    /// How many pieces the line sold: a coin's own count, and one for everything else.
    /// </summary>
    /// <remarks>
    /// A shelf piece is one physical thing and its line always says 1. A coin line's quantity is a count
    /// of coins, so two çeyrek on one line are two pieces. A bar's and hurda's quantity is grams — five
    /// grams of gram altın are one sale, not five.
    /// </remarks>
    public int Pieces { get; init; }

    /// <summary>
    /// What the line weighed, in grams: a shelf piece's net weight, a bar's or hurda's grams — and nothing
    /// for a coin, whose quantity is a count.
    /// </summary>
    /// <remarks>The weight on the scale, not the has it counts for — that is <c>SaleDocumentItem.FineValue</c>.</remarks>
    public decimal? Grams { get; init; }
}

/// <summary>
/// What a sale is, said once for every query that counts or lists one.
/// </summary>
/// <remarks>
/// <para><b>A sale is a goods line on a completed fiş, and nothing else is one.</b> The till writes
/// every sale as a fiş — a ring off the shelf and two çeyrek out of the drawer are lines of the same
/// document — so this is the one source: what the Gün Sonu summary, the earnings report and the invoices
/// already count. A product row's own sale stamp is a copy the fiş writes beside itself for the product
/// screens, and is read by no report of sales.</para>
///
/// <para><b>Completed only.</b> A cancelled fiş is not netted off — it is not counted at all.</para>
///
/// <para><b>Goods, not money.</b> An item line is what the drawer gave, and on a hurda alımı that is
/// lira: <c>ValuableKind.Cash</c>. Dropped here, once — the same line
/// <c>GoodsKindExtensions.ItemToGoodsKind</c> draws for the till's summary. A product line carries no
/// kind at all, and EF's own null semantics keep it: the predicate reads <c>Kind &lt;&gt; Cash OR Kind
/// IS NULL</c> in SQL.</para>
///
/// <para><b>The card is joined for what a line does not carry</b> — the category, the day the piece
/// was taken in, its public page. A left join, because a valuable has no card; and over soft-deleted
/// cards too, because a sale does not lose its category the day its card is purged. A query that reads
/// nothing off the card leaves a join on a unique key with no column read, which SQL Server removes
/// from the plan — measured: the sales report's unbounded daily grouping does not touch
/// <c>Products</c>.</para>
///
/// <para><b>Whose sales.</b> The shop's own, through the tenant filter; every shop's in the platform
/// scope, which reads across shops by name (<c>AcrossShops()</c>).</para>
/// </remarks>
internal static class SoldLines
{
    /// <summary>The scope's completed fişler, optionally one store's.</summary>
    public static IQueryable<SaleDocument> Completed(IApplicationDbContext dbContext, int? storeId) =>
        (dbContext.DataScope.IsPlatform ? dbContext.SaleDocuments.AcrossShops() : dbContext.SaleDocuments)
            .AsNoTracking()
            .Where(d => d.Status == SaleDocumentStatus.Completed)
            .WhereIf(storeId.HasValue, d => d.StoreId == storeId!.Value);

    /// <summary>Every product card of the scope's, soft-deleted ones included.</summary>
    public static IQueryable<Product> Cards(IApplicationDbContext dbContext) =>
        (dbContext.DataScope.IsPlatform ? dbContext.Products.AcrossShops() : dbContext.Products)
            .AsNoTracking()
            .WithDeleted();

    /// <summary>The goods lines of <paramref name="completed"/>, each beside its fiş and its card.</summary>
    public static IQueryable<SoldLine> Of(IQueryable<SaleDocument> completed, IQueryable<Product> cards) =>
        completed
            .SelectMany(d => d.Items, (d, i) => new { Fis = d, Line = i })
            .Where(x => x.Line.Kind != ValuableKind.Cash)
            .LeftJoin(
                cards,
                x => x.Line.ProductId,
                card => (int?)card.Id,
                (x, card) =>
                    new SoldLine
                    {
                        Fis = x.Fis,
                        Line = x.Line,
                        Card = card,
                        Pieces = x.Line.Kind == ValuableKind.GoldCoin ? (int)x.Line.Quantity : 1,
                        Grams =
                            x.Line.ProductId != null ? x.Line.NetWeight
                            : x.Line.Kind != ValuableKind.GoldCoin ? x.Line.Quantity
                            : null,
                    }
            );
}
