using KuyumSmart.Application.Reports.Common;
using KuyumSmart.Application.Sales.Common;
using KuyumSmart.Application.Vaults.Common;
using KuyumSmart.Domain.Sales;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Application.Reports.GetProfitReport;

/// <summary>
/// What the shop actually earned over a period, in has — by day, by product, by seller and by store.
/// </summary>
/// <remarks>
/// <para><b>Reads <c>SaleDocuments</c>, not <c>Products.Sold*</c>.</b> The sales analytics on the
/// dashboard run off the product table and always have; profit cannot, because half of it is not on a
/// product at all — a hurda bought under the shop's own milyem earns money without any piece being
/// sold. Two sources, two questions, and neither is a worse version of the other.</para>
///
/// <para>Selects through <see cref="ISaleFilter"/> like the fiş list, the export and the summary, so
/// none of the four can disagree about which fişler a day holds.</para>
/// </remarks>
/// <param name="VaultId">
/// Optional drawer filter, matching the day summary beside it — the two live on one screen now
/// and a single filter has to drive both. Replaces a store filter that said almost the same
/// thing less precisely: a drawer belongs to exactly one store, and `SaleDocuments` is indexed on
/// `(VaultId, OccurredAt)`, which a store filter could not use. The by-store ranking below is
/// unaffected — a breakdown and a filter are different questions.
/// </param>
public sealed record GetProfitReportQuery(DateOnly? From = null, DateOnly? To = null, int? VaultId = null)
    : IQuery<ProfitReportDto>,
        ICacheableQuery,
        ITenantScoped,
        ISaleFilter
{
    /// <summary>How many products the ranking carries. Beyond this nobody reads, and the payload grows.</summary>
    internal const int RankedProducts = 20;

    /// <summary>
    /// Written by hand, and every filter is in it. The interface default is <c>GetType().Name</c>,
    /// which would serve one caller's March figures to the next caller asking about today — the
    /// single most expensive mistake available on a cached, filtered query.
    /// </summary>
    /// <remarks>
    /// <b>Only as honest as the period it is given, which is why <see cref="ForDay"/> runs before the
    /// pipeline.</b> An omitted bound means "today", and "today" is not a constant: the default
    /// question cached at 23:58 under an empty key was still being served at 00:05, yesterday's
    /// totals and rankings under today's heading, with the payload's own From/To disagreeing with the
    /// filter on screen.
    /// </remarks>
    string ICacheableQuery.CacheKey => $"{nameof(GetProfitReportQuery)}:{From}:{To}:{VaultId}";

    /// <summary>
    /// Shorter than the 30-minute default: this is a shop owner watching the day, and a sale rung up
    /// five minutes ago should show on the next reload.
    /// </summary>
    TimeSpan? ICacheableQuery.Expiration => TimeSpan.FromMinutes(15);

    IReadOnlyCollection<string>? ICacheableQuery.Tags => [CacheTags.ProfitReport];

    /// <summary>
    /// Completed only. A cancelled fiş is not netted off, it is not counted — a day showing both the
    /// sale and its reversal reads as twice the business that happened.
    /// </summary>
    SaleDocumentStatus? ISaleFilter.Status => SaleDocumentStatus.Completed;

    /// <summary>Never narrowed to one customer: the question is what the shop made, from anyone.</summary>
    int? ISaleFilter.CustomerId => null;

    /// <summary>A period is not looked up by name — the fiş list is where a document is found.</summary>
    string? ISaleFilter.SearchTerm => null;

    /// <summary>This query with an omitted bound read as <paramref name="today"/>.</summary>
    /// <remarks>
    /// <para><b>The default is resolved before the query is sent, not inside the handler</b>, because
    /// <see cref="ICacheableQuery.CacheKey"/> is built from the request the pipeline receives. Left
    /// to the handler, the open-ended question — the one the screen asks on every open — cached under
    /// a key with two empty dates in it, and the entry outlived the day it described.</para>
    ///
    /// <para>Idempotent, and the one place the rule is spelled: the endpoint applies it so the key is
    /// right, the handler applies it again so a second sender cannot get an unbounded aggregate over
    /// every fiş the shop ever wrote.</para>
    /// </remarks>
    public GetProfitReportQuery ForDay(DateOnly today) => this with { From = From ?? today, To = To ?? today };
}

internal sealed class GetProfitReportQueryHandler(
    IApplicationDbContext context,
    ICurrentUser currentUser,
    TimeProvider timeProvider
) : IQueryHandler<GetProfitReportQuery, ProfitReportDto>
{
    public async Task<Result<ProfitReportDto>> Handle(GetProfitReportQuery request, CancellationToken cancellationToken)
    {
        // Defaulted rather than left open: an omitted bound reads as "today", and an unbounded
        // aggregate over every fiş the shop ever wrote is not what anyone asking meant. Ordinarily a
        // no-op — the endpoint has already resolved it, so that the cache key says which day this is
        // — and kept here because the rule belongs to the query rather than to one sender.
        var filter = request.ForDay(timeProvider.GetUtcToday());
        var from = filter.From!.Value;
        var to = filter.To!.Value;

        var reachable = context.Vaults.AsNoTracking().OfAnyKind().Accessible(currentUser).Select(v => v.Id);

        var documents = context
            .SaleDocuments.AsNoTracking()
            // Drawer, dates and completed-only all travel in the filter — the same one the fiş list,
            // the export and the day summary use, so none of the four can disagree about which
            // fişler a day holds. `reachable` is what keeps a seller out of another branch's figures.
            .ApplySaleFilters(filter, reachable, context.Customers);

        // Sequential, never Task.WhenAll: IApplicationDbContext is scoped and not thread-safe, and
        // two aggregates racing on one connection fail in ways that look like data problems.
        var totals = await TotalsAsync(documents, cancellationToken);
        var daily = await DailyAsync(documents, cancellationToken);
        var byProduct = await ByProductAsync(documents, GetProfitReportQuery.RankedProducts, cancellationToken);
        var bySeller = await BySellerAsync(documents, cancellationToken);
        var byStore = await ByStoreAsync(documents, cancellationToken);
        var byTender = await ByTenderAsync(documents, cancellationToken);

        return Result.Success(new ProfitReportDto(from, to, totals, daily, byProduct, bySeller, byStore, byTender));
    }

    /// <remarks>
    /// One pass over the documents. Everything here is a document column — the per-line detail is
    /// folded at write time precisely so this query never has to join to read a headline.
    /// </remarks>
    private static async Task<ProfitTotalsDto> TotalsAsync(
        IQueryable<SaleDocument> documents,
        CancellationToken cancellationToken
    )
    {
        // Projected to an anonymous type and mapped after materialisation: EF rewrites aggregates
        // projected straight into a record constructor as AsQueryable() calls and refuses to translate.
        var row = await documents
            .GroupBy(_ => 1)
            .Select(g => new
            {
                DocumentCount = g.Count(),
                UnsealedDocumentCount = g.Count(d => d.PureGoldRate == null),
                UncostedLineCount = g.Sum(d => (int)d.UncostedLineCount),
                Cost = g.Sum(d => d.CostPureGold),
                Target = g.Sum(d => d.TargetPureGold),
                Realized = g.Sum(d => d.RealizedPureGold),
                ItemProfit = g.Sum(d => d.ItemProfitPureGold),
                DrawerProfit = g.Sum(d => d.DrawerProfitPureGold),
                TenderProfit = g.Sum(d => d.TenderProfitPureGold),
                FinenessSurplus = g.Sum(d => d.FinenessSurplusPureGold),
            })
            .FirstOrDefaultAsync(cancellationToken);

        if (row is null)
            return new ProfitTotalsDto(0, 0, 0, 0m, 0m, 0m, 0m, 0m, 0m, 0m, 0m, 0m, 0m);

        var targetProfit = SaleProfitMath.TargetProfit(row.Cost, row.Target);

        return new ProfitTotalsDto(
            row.DocumentCount,
            row.UnsealedDocumentCount,
            row.UncostedLineCount,
            row.Cost,
            row.Target,
            row.Realized,
            row.ItemProfit,
            row.DrawerProfit,
            row.TenderProfit,
            row.ItemProfit + row.TenderProfit,
            targetProfit,
            // Labelled lines only, both sides. Target − Cost already leaves a drawer line out —
            // the fold reads its cost in place of its absent target — so counting its gain in the
            // profit term alone would report a discounted ring as beating the shop's price list.
            SaleProfitMath.TargetVariance(row.Cost, row.Target, row.ItemProfit - row.DrawerProfit),
            row.FinenessSurplus
        );
    }

    /// <remarks>
    /// Grouped on the date parts rather than <c>OccurredAt.Date</c>: a <c>DateTimeOffset</c>'s
    /// <c>.Date</c> does not translate, and the sales report next door already spells it this way.
    /// </remarks>
    private static async Task<IReadOnlyList<ProfitDayDto>> DailyAsync(
        IQueryable<SaleDocument> documents,
        CancellationToken cancellationToken
    )
    {
        var rows = await documents
            .GroupBy(d => new
            {
                d.OccurredAt.Year,
                d.OccurredAt.Month,
                d.OccurredAt.Day,
            })
            .Select(g => new
            {
                g.Key.Year,
                g.Key.Month,
                g.Key.Day,
                DocumentCount = g.Count(),
                ItemProfit = g.Sum(d => d.ItemProfitPureGold),
                TenderProfit = g.Sum(d => d.TenderProfitPureGold),
            })
            .ToListAsync(cancellationToken);

        return
        [
            .. rows.Select(r => new ProfitDayDto(
                    new DateOnly(r.Year, r.Month, r.Day),
                    r.DocumentCount,
                    r.ItemProfit,
                    r.TenderProfit
                ))
                .OrderBy(d => d.Day),
        ];
    }

    /// <remarks>
    /// <para>The one ranking that has to reach the lines, because a product is a property of a line and
    /// not of the fiş. Grouped on the <b>snapshot</b> name, so a piece that has since been renamed or
    /// trashed still reads as what it was sold as — the same reason the line carries the snapshot at
    /// all.</para>
    ///
    /// <para>Ordered by profit and capped: a shop with nine thousand SKUs does not want nine thousand
    /// rows, and the question being asked is "which pieces made us money".</para>
    /// </remarks>
    private static async Task<IReadOnlyList<ProfitRankRowDto>> ByProductAsync(
        IQueryable<SaleDocument> documents,
        int take,
        CancellationToken cancellationToken
    )
    {
        var rows = await documents
            .SelectMany(d => d.Items)
            .Where(i => i.ProductId != null && i.ProfitPureGoldGrams != null)
            .GroupBy(i => new
            {
                i.ProductId,
                i.ProductCode,
                i.ProductName,
            })
            .Select(g => new
            {
                g.Key.ProductId,
                g.Key.ProductCode,
                g.Key.ProductName,
                SaleCount = g.Count(),
                Profit = g.Sum(i => i.ProfitPureGoldGrams ?? 0m),
            })
            .OrderByDescending(r => r.Profit)
            .Take(take)
            .ToListAsync(cancellationToken);

        return
        [
            .. rows.Select(r => new ProfitRankRowDto(
                r.ProductId,
                // Code first: it is what a jeweler reads a shelf by, and two pieces may share a name.
                string.IsNullOrWhiteSpace(r.ProductName)
                    ? r.ProductCode ?? string.Empty
                    : $"{r.ProductCode} · {r.ProductName}",
                r.SaleCount,
                r.Profit
            )),
        ];
    }

    /// <remarks>
    /// <para>Grouped on the <b>snapshot</b> name beside the id, so a seller who has left still reads as
    /// themselves — the fiş carries the name for exactly this reason, and joining to the user table
    /// would drop their rows the day the account is removed.</para>
    ///
    /// <para>Written out rather than shared with <see cref="ByStoreAsync"/> behind a generic: the two
    /// group by different shapes, and the abstraction that unified them could not be translated to SQL
    /// — it compiled, ran, and returned nothing.</para>
    /// </remarks>
    private static async Task<IReadOnlyList<ProfitRankRowDto>> BySellerAsync(
        IQueryable<SaleDocument> documents,
        CancellationToken cancellationToken
    )
    {
        var rows = await documents
            .GroupBy(d => new { d.SellerId, d.SellerFullName })
            .Select(g => new
            {
                g.Key.SellerId,
                g.Key.SellerFullName,
                SaleCount = g.Count(),
                Profit = g.Sum(d => d.ItemProfitPureGold + d.TenderProfitPureGold),
            })
            .ToListAsync(cancellationToken);

        return
        [
            .. rows.Select(r => new ProfitRankRowDto(r.SellerId, r.SellerFullName, r.SaleCount, r.Profit))
                .OrderByDescending(r => r.Profit),
        ];
    }

    /// <remarks>
    /// <para>Grouped on the four ledger columns rather than on <c>AssetKey</c>, so the client gets the
    /// same shape it names every other valuable by.</para>
    ///
    /// <para><b>Only lines that took a position are counted.</b> Money in the fiş's own currency
    /// settles it at face and earns nothing by design — that is the shop owner's <c>NG = 0,0000</c> —
    /// and a list padded with rows of nought would bury the hurda that is the question being asked.</para>
    /// </remarks>
    private static async Task<IReadOnlyList<ProfitTenderRowDto>> ByTenderAsync(
        IQueryable<SaleDocument> documents,
        CancellationToken cancellationToken
    )
    {
        var rows = await documents
            .SelectMany(d => d.Tenders)
            .Where(t => t.ProfitPureGoldGrams != null && t.ProfitPureGoldGrams != 0m)
            .GroupBy(t => new
            {
                t.Kind,
                t.Currency,
                t.Purity,
                t.GoldCoinId,
            })
            .Select(g => new
            {
                g.Key.Kind,
                g.Key.Currency,
                g.Key.Purity,
                g.Key.GoldCoinId,
                TenderCount = g.Count(),
                Profit = g.Sum(t => t.ProfitPureGoldGrams ?? 0m),
            })
            .ToListAsync(cancellationToken);

        return
        [
            .. rows.Select(r => new ProfitTenderRowDto(
                    ValuableRefDto.From(ValuableRef.From(r.Kind, r.Currency, r.Purity, r.GoldCoinId)),
                    r.TenderCount,
                    r.Profit
                ))
                .OrderByDescending(r => r.Profit),
        ];
    }

    /// <remarks>
    /// The label is left empty and the id travels alone: the client already holds the store list, and
    /// a name resolved here would be a second copy that goes stale the day a branch is renamed.
    /// </remarks>
    private static async Task<IReadOnlyList<ProfitRankRowDto>> ByStoreAsync(
        IQueryable<SaleDocument> documents,
        CancellationToken cancellationToken
    )
    {
        var rows = await documents
            .GroupBy(d => d.StoreId)
            .Select(g => new
            {
                StoreId = g.Key,
                SaleCount = g.Count(),
                Profit = g.Sum(d => d.ItemProfitPureGold + d.TenderProfitPureGold),
            })
            .ToListAsync(cancellationToken);

        return
        [
            .. rows.Select(r => new ProfitRankRowDto(r.StoreId, string.Empty, r.SaleCount, r.Profit))
                .OrderByDescending(r => r.Profit),
        ];
    }
}
