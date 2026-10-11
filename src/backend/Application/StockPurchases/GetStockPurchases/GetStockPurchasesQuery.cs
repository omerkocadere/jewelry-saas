using KuyumSmart.Application.CurrentAccounts.Common;
using KuyumSmart.Application.StockPurchases.Common;
using KuyumSmart.Domain.StockPurchases;

namespace KuyumSmart.Application.StockPurchases.GetStockPurchases;

/// <summary>The stock purchases, newest first.</summary>
/// <remarks>
/// Not cacheable, for the reason the fiş list is not: it is refreshed by whoever just recorded one,
/// and a purchase saved thirty seconds ago that is missing from it reads as one that did not save.
/// </remarks>
public sealed record GetStockPurchasesQuery
    : QueryParamsBase,
        IQuery<PaginatedList<StockPurchaseListItemDto>>,
        ITenantScoped
{
    /// <summary>
    /// One supplier's purchases. Nullable because minimal-API binding makes a non-nullable value type
    /// on an <c>[AsParameters]</c> record required.
    /// </summary>
    public int? CounterpartyId { get; init; }

    public StockPurchaseStatus? Status { get; init; }

    /// <summary>The first day, inclusive — a calendar day, read as a UTC date like every list here.</summary>
    public DateOnly? From { get; init; }

    /// <summary>The last day, inclusive to its end.</summary>
    public DateOnly? To { get; init; }
}

internal sealed class GetStockPurchasesQueryHandler(IApplicationDbContext context, ICurrentUser currentUser)
    : IQueryHandler<GetStockPurchasesQuery, PaginatedList<StockPurchaseListItemDto>>
{
    public async Task<Result<PaginatedList<StockPurchaseListItemDto>>> Handle(
        GetStockPurchasesQuery request,
        CancellationToken cancellationToken
    )
    {
        // Days in, instants out, at an explicit UTC anchor — the conversion SaleFilters makes, for the
        // same reason: a browser's local midnight is the day before in UTC.
        var fromUtc = request.From?.AtMidnightUtc();
        var toExclusiveUtc = request.To?.AtMidnightUtc().EndOfDayExclusive();

        var purchases = context
            .StockPurchases.AsNoTracking()
            .Accessible(context, currentUser)
            .WhereIf(request.CounterpartyId, p => p.CounterpartyId == request.CounterpartyId!.Value)
            .WhereIf(request.Status, p => p.Status == request.Status!.Value)
            .WhereIf(fromUtc, p => p.OccurredAt >= fromUtc!.Value)
            .WhereIf(toExclusiveUtc, p => p.OccurredAt < toExclusiveUtc!.Value);

        // Counted on the purchases rather than on the projection: every row below carries correlated
        // reads a COUNT has no use for.
        var page = await purchases
            .OrderByDescending(p => p.OccurredAt)
            .ThenByDescending(p => p.Id)
            .Select(p => new Row(
                p.Id,
                p.Status,
                p.OccurredAt,
                p.CounterpartyId,
                // Removed cards included: a card is soft-deleted once its account is settled, and a
                // purchase from last year still has to say whom it was bought from.
                context
                    .Counterparties.WithDeleted()
                    .Where(c => c.Id == p.CounterpartyId)
                    .Select(c => c.FullName)
                    .FirstOrDefault()
                    ?? string.Empty,
                p.VaultId,
                context.Vaults.Where(v => v.Id == p.VaultId).Select(v => v.Name).FirstOrDefault() ?? string.Empty,
                p.RecordedByFullName
            ))
            .PageByAsync(request, purchases, cancellationToken);

        if (page.Items.Count == 0)
            return Result.Success(page.Map(row => row.With([], [])));

        // The page's lines in one read, folded in memory: what a purchase owes is StockPurchaseDebt.Of,
        // and a second spelling of that fold in SQL would be the one that rounds differently.
        var ids = page.Items.Select(row => row.Id).ToList();

        var lines = await context
            .StockPurchaseLines.AsNoTracking()
            .Where(line => ids.Contains(line.StockPurchaseId))
            .ToListAsync(cancellationToken);

        var linesByPurchase = lines.ToLookup(line => line.StockPurchaseId);

        // Where each supplier stands today, beside the debt the purchase created — see SupplierStanding.
        var standings = await context.SupplierStandingsAsync(
            currentUser,
            page.Items.Select(row => row.CounterpartyId),
            cancellationToken
        );

        return Result.Success(
            page.Map(row =>
                row.With([.. linesByPurchase[row.Id]], standings.GetValueOrDefault(row.CounterpartyId) ?? [])
            )
        );
    }

    /// <summary>One purchase of the page, before its lines are read.</summary>
    private sealed record Row(
        int Id,
        StockPurchaseStatus Status,
        DateTimeOffset OccurredAt,
        int CounterpartyId,
        string CounterpartyName,
        int VaultId,
        string VaultName,
        string RecordedByFullName
    )
    {
        public StockPurchaseListItemDto With(
            IReadOnlyCollection<StockPurchaseLine> lines,
            IReadOnlyList<CurrentAccountBalanceDto> counterpartyBalances
        ) =>
            new(
                Id,
                StockPurchase.NumberOf(Id),
                Status,
                OccurredAt,
                CounterpartyId,
                CounterpartyName,
                VaultId,
                VaultName,
                lines.Sum(line => line.Grams),
                lines.Sum(line => line.FineGrams),
                StockPurchaseDebtDto.ListOf(lines),
                counterpartyBalances,
                RecordedByFullName
            );
    }
}
