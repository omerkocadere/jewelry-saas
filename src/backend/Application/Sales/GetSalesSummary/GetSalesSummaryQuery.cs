using KuyumSmart.Application.Sales.Common;
using KuyumSmart.Application.Vaults.Common;
using KuyumSmart.Domain.Sales;

namespace KuyumSmart.Application.Sales.GetSalesSummary;

/// <summary>
/// What a drawer took in over a period, split by how it was paid.
/// </summary>
/// <remarks>
/// <para>The jeweler's own question: <i>"A numaralı deponun toplamında şu kadar nakit oluştu, şu
/// kadar banka havalesi oluşmuş."</i></para>
///
/// <para><b>This is the only place card and transfer totals exist.</b> Neither reaches a
/// <c>VaultMovement</c> — the money is at the bank, not in the çekmece, and booking it as drawer cash
/// would inflate every morning count by exactly the card total. So the split comes off the documents,
/// which is why <c>SaleDocuments</c> carries an index on <c>(VaultId, OccurredAt)</c>.</para>
/// </remarks>
public sealed record GetSalesSummaryQuery : IQuery<SalesSummaryDto>, ITenantScoped
{
    public int? VaultId { get; init; }

    /// <summary>Inclusive. Defaults to today when the caller sends neither bound.</summary>
    public DateTimeOffset? From { get; init; }

    /// <summary>Inclusive to the end of that day.</summary>
    public DateTimeOffset? To { get; init; }
}

internal sealed class GetSalesSummaryQueryHandler(
    IApplicationDbContext context,
    ICurrentUser currentUser,
    TimeProvider timeProvider
) : IQueryHandler<GetSalesSummaryQuery, SalesSummaryDto>
{
    public async Task<Result<SalesSummaryDto>> Handle(
        GetSalesSummaryQuery request,
        CancellationToken cancellationToken
    )
    {
        var today = timeProvider.GetUtcNow();
        var from = (request.From ?? today).Date;

        // Exclusive upper bound over a full day: the client sends midnight, and a fiş at 14:00 on the
        // last day of the range belongs in it.
        var toExclusive = (request.To ?? today).Date.AddDays(1);

        var reachable = await context
            .Vaults.AsNoTracking()
            .Accessible(currentUser)
            .Select(v => v.Id)
            .ToListAsync(cancellationToken);

        var documents = context
            .SaleDocuments.AsNoTracking()
            // Cancelled fişler are excluded rather than netted: a day whose takings and reversals both
            // show reads as twice the business that happened.
            .Where(d =>
                d.Status == SaleDocumentStatus.Completed
                && reachable.Contains(d.VaultId)
                && d.OccurredAt >= from
                && d.OccurredAt < toExclusive
            )
            .WhereIf(request.VaultId, d => d.VaultId == request.VaultId!.Value);

        var totals = await documents
            .GroupBy(_ => 1)
            .Select(g => new
            {
                DocumentCount = g.Count(),
                ItemsTotal = g.Sum(d => d.ItemsTotal),
                TendersTotal = g.Sum(d => d.TendersTotal),
                CurrentAccountAmount = g.Sum(d => d.CurrentAccountAmount),
                PureGoldIn = g.Sum(d => d.PureGoldIn),
                PureGoldOut = g.Sum(d => d.PureGoldOut),
            })
            .FirstOrDefaultAsync(cancellationToken);

        // Projected to an anonymous type, not straight into the DTO: EF cannot translate a GroupBy
        // whose Select calls a record constructor — it rewrites the aggregates as AsQueryable() calls
        // and gives up. The shape is mapped after materialisation instead.
        var byTender = await context
            .SaleDocumentTenders.AsNoTracking()
            .Where(t => documents.Any(d => d.Id == t.SaleDocumentId))
            .GroupBy(t => t.TenderKind)
            .Select(g => new
            {
                TenderKind = g.Key,
                LineCount = g.Count(),
                Amount = g.Sum(t => t.LineAmount),
                Net = g.Sum(t => t.NetAmount),
            })
            .ToListAsync(cancellationToken);

        var tenderTotals = byTender
            .OrderBy(t => t.TenderKind)
            .Select(t => new TenderTotalDto(t.TenderKind, t.LineCount, t.Amount, t.Net))
            .ToList();

        return Result.Success(
            new SalesSummaryDto(
                from,
                toExclusive.AddDays(-1),
                totals?.DocumentCount ?? 0,
                totals?.ItemsTotal ?? 0m,
                totals?.TendersTotal ?? 0m,
                totals?.CurrentAccountAmount ?? 0m,
                totals?.PureGoldIn ?? 0m,
                totals?.PureGoldOut ?? 0m,
                tenderTotals
            )
        );
    }
}
