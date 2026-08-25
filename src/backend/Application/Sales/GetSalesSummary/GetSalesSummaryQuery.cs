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
///
/// <para>Selects through <see cref="ISaleFilter"/> like the list and the export, so the three cannot
/// disagree about which fişler a day holds — the summary totalling rows the list does not show is the
/// one bug this screen must never have.</para>
/// </remarks>
public sealed record GetSalesSummaryQuery : IQuery<SalesSummaryDto>, ITenantScoped, ISaleFilter
{
    public int? VaultId { get; init; }

    /// <inheritdoc cref="ISaleFilter.From" />
    /// <remarks>Falls back to today, as does <see cref="To"/> — a bare call answers for the day.</remarks>
    public DateOnly? From { get; init; }

    /// <inheritdoc cref="ISaleFilter.To" />
    /// <remarks><inheritdoc cref="From" path="/remarks" /></remarks>
    public DateOnly? To { get; init; }

    /// <summary>
    /// Takings, so a cancelled fiş is not netted off — it is not counted at all. A day whose takings
    /// and reversals both show reads as twice the business that happened.
    /// </summary>
    SaleDocumentStatus? ISaleFilter.Status => SaleDocumentStatus.Completed;

    /// <summary>Never narrowed to one customer: the question is what the drawer took, from anyone.</summary>
    int? ISaleFilter.CustomerId => null;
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
        var today = timeProvider.GetUtcToday();
        var from = request.From ?? today;
        var to = request.To ?? today;

        // Defaulted rather than left open: an omitted bound reads as "the day", and an unbounded
        // aggregate over every fiş the shop ever wrote is not what anyone asking meant.
        var filter = request with { From = from, To = to };

        var reachable = context.Vaults.AsNoTracking().Accessible(currentUser).Select(v => v.Id);

        var documents = context.SaleDocuments.AsNoTracking().ApplySaleFilters(filter, reachable);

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

        // Driven from the filtered documents rather than from the tenders table: the selective side is
        // the (VaultId, OccurredAt) index above, and a semi-join off the full tender table relegates it
        // to the inner side of the plan — a scan where a seek was the point of having that index.
        //
        // Projected to an anonymous type, not straight into the DTO: EF cannot translate a GroupBy
        // whose Select calls a record constructor — it rewrites the aggregates as AsQueryable() calls
        // and gives up. The shape is mapped after materialisation instead.
        var byTender = await documents
            .SelectMany(d => d.Tenders)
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
                to,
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
