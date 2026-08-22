using KuyumSmart.Application.CurrentAccounts.Common;
using KuyumSmart.Domain.CurrentAccounts;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Application.CurrentAccounts.GetEntries;

/// <summary>One customer's ledger, newest first — the "Cari Hareketler" tab.</summary>
public sealed record GetCurrentAccountEntriesQuery
    : QueryParamsBase,
        IQuery<PaginatedList<CurrentAccountEntryDto>>,
        ITenantScoped
{
    public int CustomerId { get; init; }

    /// <summary>Left null the tab shows every register at once, which is how a card is usually read.</summary>
    public SettlementUnit? Unit { get; init; }

    public DateTimeOffset? From { get; init; }

    public DateTimeOffset? To { get; init; }
}

internal sealed class GetCurrentAccountEntriesQueryHandler(IApplicationDbContext context)
    : IQueryHandler<GetCurrentAccountEntriesQuery, PaginatedList<CurrentAccountEntryDto>>
{
    public async Task<Result<PaginatedList<CurrentAccountEntryDto>>> Handle(
        GetCurrentAccountEntriesQuery request,
        CancellationToken cancellationToken
    )
    {
        var accountId = await context
            .CurrentAccounts.Where(a => a.CustomerId == request.CustomerId)
            .Select(a => (int?)a.Id)
            .FirstOrDefaultAsync(cancellationToken);

        if (accountId is null)
            return Result.Failure<PaginatedList<CurrentAccountEntryDto>>(
                CurrentAccountErrors.NotFound(request.CustomerId)
            );

        var page = await context
            .CurrentAccountEntries.AsNoTracking()
            .Where(e => e.CurrentAccountId == accountId)
            .WhereIf(request.Unit, e => e.Unit == request.Unit!.Value)
            .WhereIf(request.From, e => e.OccurredAt >= request.From!.Value)
            // Exclusive upper bound over a full day: the client sends midnight, and a movement posted
            // at 14:00 on the last day of the range belongs in it.
            .WhereIf(request.To, e => e.OccurredAt < request.To!.Value.AddDays(1))
            .OrderByDescending(e => e.OccurredAt)
            .ThenByDescending(e => e.Id)
            .Select(e => new CurrentAccountEntryDto(
                e.Id,
                e.OccurredAt,
                e.Unit,
                e.Amount,
                e.EntryType,
                e.SourceKind,
                e.SourceId,
                e.Description,
                e.ActorFullName
            ))
            .PageByAsync(request);

        return Result.Success(page);
    }
}
