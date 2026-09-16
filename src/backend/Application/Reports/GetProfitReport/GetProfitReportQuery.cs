using KuyumSmart.Application.Reports.Common;
using KuyumSmart.Application.Sales.Common;
using KuyumSmart.Application.Vaults.Common;
using KuyumSmart.Domain.Sales;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Application.Reports.GetProfitReport;

/// <summary>
/// What the shop earned over a period — by day, by seller and by store, each summed per unit.
/// </summary>
/// <remarks>
/// <para><b>Reads <c>SaleDocuments</c>, not <c>Products.Sold*</c>.</b> Profit is a figure of the whole
/// fiş — the has that came in less the has that went out — and a hurda bought well earns it without
/// any piece being sold. The product table cannot answer that question.</para>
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

/// <remarks>
/// <para><b>Two reads per slice, and that is the shape of the question.</b> How many fişler a slice
/// holds is a count of documents; what they earned is a sum over their profit rows, grouped by unit as
/// well. One query over the joined rows would drop every uncomputed fiş — it has no rows to join — and
/// count a fiş that earned in two currencies twice.</para>
///
/// <para><b>A unit's own count comes with its sum.</b> A document has at most one profit row per unit
/// (the table's key), so counting a unit's rows counts exactly the fişler that earned in it.</para>
///
/// <para>Every figure is read off the document and its own profit rows, never off the lines: the fold
/// happened at write time precisely so a headline is a grouped read.</para>
///
/// <para>Aggregates are projected to anonymous types and mapped after materialisation: EF rewrites
/// aggregates projected straight into a record constructor as <c>AsQueryable()</c> calls and refuses
/// to translate.</para>
/// </remarks>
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
        var bySeller = await BySellerAsync(documents, cancellationToken);
        var byStore = await ByStoreAsync(documents, cancellationToken);

        return Result.Success(new ProfitReportDto(from, to, totals, daily, bySeller, byStore));
    }

    private static async Task<ProfitTotalsDto> TotalsAsync(
        IQueryable<SaleDocument> documents,
        CancellationToken cancellationToken
    )
    {
        var counts = await documents
            .GroupBy(_ => 1)
            .Select(g => new { DocumentCount = g.Count(), Uncomputed = g.Count(d => d.IsProfitUncomputed) })
            .FirstOrDefaultAsync(cancellationToken);

        var sums = await documents
            .SelectMany(d => d.Profits)
            .GroupBy(p => p.Unit)
            .Select(g => new
            {
                Unit = g.Key,
                Amount = g.Sum(p => p.Amount),
                Count = g.Count(),
            })
            .ToListAsync(cancellationToken);

        return new ProfitTotalsDto(
            counts?.DocumentCount ?? 0,
            counts?.Uncomputed ?? 0,
            Rows(sums.Select(s => (s.Unit, s.Amount, s.Count)))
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
        var counts = await documents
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
            })
            .ToListAsync(cancellationToken);

        var sums = await documents
            .SelectMany(
                d => d.Profits,
                (d, p) => new
                {
                    d.OccurredAt.Year,
                    d.OccurredAt.Month,
                    d.OccurredAt.Day,
                    p.Unit,
                    p.Amount,
                }
            )
            .GroupBy(r => new
            {
                r.Year,
                r.Month,
                r.Day,
                r.Unit,
            })
            .Select(g => new
            {
                g.Key.Year,
                g.Key.Month,
                g.Key.Day,
                g.Key.Unit,
                Amount = g.Sum(r => r.Amount),
                Count = g.Count(),
            })
            .ToListAsync(cancellationToken);

        var byDay = sums.ToLookup(s => new DateOnly(s.Year, s.Month, s.Day), s => (s.Unit, s.Amount, s.Count));

        return
        [
            .. counts
                .Select(c =>
                {
                    var day = new DateOnly(c.Year, c.Month, c.Day);
                    return new ProfitDayDto(day, c.DocumentCount, Rows(byDay[day]));
                })
                .OrderBy(d => d.Day),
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
        var counts = await documents
            .GroupBy(d => new { d.SellerId, d.SellerFullName })
            .Select(g => new
            {
                g.Key.SellerId,
                g.Key.SellerFullName,
                SaleCount = g.Count(),
            })
            .ToListAsync(cancellationToken);

        var sums = await documents
            .SelectMany(
                d => d.Profits,
                (d, p) => new
                {
                    d.SellerId,
                    d.SellerFullName,
                    p.Unit,
                    p.Amount,
                }
            )
            .GroupBy(r => new
            {
                r.SellerId,
                r.SellerFullName,
                r.Unit,
            })
            .Select(g => new
            {
                g.Key.SellerId,
                g.Key.SellerFullName,
                g.Key.Unit,
                Amount = g.Sum(r => r.Amount),
                Count = g.Count(),
            })
            .ToListAsync(cancellationToken);

        var bySeller = sums.ToLookup(s => (s.SellerId, s.SellerFullName), s => (s.Unit, s.Amount, s.Count));

        return Ranked(
            counts.Select(c => new ProfitRankRowDto(
                c.SellerId,
                c.SellerFullName,
                c.SaleCount,
                Rows(bySeller[(c.SellerId, c.SellerFullName)])
            ))
        );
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
        var counts = await documents
            .GroupBy(d => d.StoreId)
            .Select(g => new { StoreId = g.Key, SaleCount = g.Count() })
            .ToListAsync(cancellationToken);

        var sums = await documents
            .SelectMany(
                d => d.Profits,
                (d, p) => new
                {
                    d.StoreId,
                    p.Unit,
                    p.Amount,
                }
            )
            .GroupBy(r => new { r.StoreId, r.Unit })
            .Select(g => new
            {
                g.Key.StoreId,
                g.Key.Unit,
                Amount = g.Sum(r => r.Amount),
                Count = g.Count(),
            })
            .ToListAsync(cancellationToken);

        var byStore = sums.ToLookup(s => s.StoreId, s => (s.Unit, s.Amount, s.Count));

        return Ranked(
            counts.Select(c => new ProfitRankRowDto(c.StoreId, string.Empty, c.SaleCount, Rows(byStore[c.StoreId])))
        );
    }

    /// <summary>One slice's per-unit sums, in a fixed unit order so a screen never reshuffles them.</summary>
    private static IReadOnlyList<ProfitUnitTotalDto> Rows(
        IEnumerable<(SettlementUnit Unit, decimal Amount, int Count)> sums
    ) => [.. sums.OrderBy(s => s.Unit).Select(s => new ProfitUnitTotalDto(s.Unit, s.Amount, s.Count))];

    /// <summary>Busiest first.</summary>
    /// <remarks>
    /// <b>Ranked by fişler, not by profit</b>: a row earning in two units has no single figure to sort
    /// on, and choosing one unit to rank by would bury a seller who sold only watches.
    /// </remarks>
    private static IReadOnlyList<ProfitRankRowDto> Ranked(IEnumerable<ProfitRankRowDto> rows) =>
        [.. rows.OrderByDescending(r => r.SaleCount).ThenBy(r => r.Id)];
}
