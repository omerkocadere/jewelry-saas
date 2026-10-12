using KuyumSmart.Domain.Compliance;

namespace KuyumSmart.Application.Compliance.Reviews.GetFreezeListMatches;

/// <summary>The shop's reviews, waiting ones first, newest first.</summary>
public sealed record GetFreezeListMatchesQuery
    : QueryParamsBase,
        IQuery<PaginatedList<FreezeListMatchListItemDto>>,
        ITenantScoped
{
    public FreezeListMatchStatus? Status { get; init; }
}

internal sealed class GetFreezeListMatchesQueryHandler(IApplicationDbContext context, ICurrentUser currentUser)
    : IQueryHandler<GetFreezeListMatchesQuery, PaginatedList<FreezeListMatchListItemDto>>
{
    public async Task<Result<PaginatedList<FreezeListMatchListItemDto>>> Handle(
        GetFreezeListMatchesQuery request,
        CancellationToken cancellationToken
    )
    {
        if (ComplianceAccess.Refusal(currentUser) is { } refusal)
            return Result.Failure<PaginatedList<FreezeListMatchListItemDto>>(refusal);

        // Pending(1) < FalsePositive(2) < Confirmed(3), so ordering by the status puts the waiting ones first. The sort
        // is written on the joined rows and the DTO is built last: EF cannot order by a member of a constructor
        // projection.
        return await context
            .FreezeListMatches.WhereIf(request.Status, m => m.Status == request.Status!.Value)
            .Join(
                context.Counterparties.WithDeleted(),
                m => m.CounterpartyId,
                c => c.Id,
                (m, c) => new { Match = m, CounterpartyName = c.FullName }
            )
            .OrderBy(row => row.Match.Status)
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
