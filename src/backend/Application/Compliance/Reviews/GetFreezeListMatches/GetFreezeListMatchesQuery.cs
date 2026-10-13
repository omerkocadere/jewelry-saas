using KuyumSmart.Domain.Compliance;

namespace KuyumSmart.Application.Compliance.Reviews.GetFreezeListMatches;

/// <summary>The shop's reviews: waiting ones first, then the confirmed ones that still hold, then the closed ones; newest
/// first within each.</summary>
public sealed record GetFreezeListMatchesQuery
    : QueryParamsBase,
        IQuery<PaginatedList<FreezeListMatchListItemDto>>,
        ITenantScoped
{
    public FreezeListMatchStatus? Status { get; init; }
}

internal sealed class GetFreezeListMatchesQueryHandler(IApplicationDbContext context)
    : IQueryHandler<GetFreezeListMatchesQuery, PaginatedList<FreezeListMatchListItemDto>>
{
    public async Task<Result<PaginatedList<FreezeListMatchListItemDto>>> Handle(
        GetFreezeListMatchesQuery request,
        CancellationToken cancellationToken
    )
    {
        // By what is still open, not by the enum's number: a confirmed match still holds the card and carries a reporting
        // duty, so it sits above the closed ones (Confirmed is 3, after FalsePositive's 2). The sort is written on the
        // joined rows and the DTO is built last: EF cannot order by a member of a constructor projection.
        return await context
            .FreezeListMatches.WhereIf(request.Status, m => m.Status == request.Status!.Value)
            .Join(
                context.Counterparties.WithDeleted(),
                m => m.CounterpartyId,
                c => c.Id,
                (m, c) => new { Match = m, CounterpartyName = c.FullName }
            )
            .OrderBy(row =>
                row.Match.Status == FreezeListMatchStatus.Pending ? 0
                : row.Match.Status == FreezeListMatchStatus.Confirmed ? 1
                : row.Match.Status == FreezeListMatchStatus.FalsePositive ? 2
                : 3
            )
            .ThenByDescending(row => row.Match.FirstSeenAt)
            .ThenBy(row => row.Match.Id)
            .Select(row => new FreezeListMatchListItemDto(
                row.Match.Id,
                row.Match.CounterpartyId,
                row.CounterpartyName,
                row.Match.Kind,
                row.Match.EntrySection,
                row.Match.Status,
                row.Match.FirstSeenAt,
                row.Match.DecidedAt
            ))
            .PageByAsync(request, cancellationToken);
    }
}
