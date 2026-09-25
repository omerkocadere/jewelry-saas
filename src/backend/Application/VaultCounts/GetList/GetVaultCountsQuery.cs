using KuyumSmart.Application.Common.UserNames;
using KuyumSmart.Application.Vaults.Common;
using KuyumSmart.Domain.Vaults;

namespace KuyumSmart.Application.VaultCounts.GetList;

/// <summary>A count sheet as the history list shows it — no lines, just how it went.</summary>
/// <param name="DifferenceLineCount">
/// Lines that ended up disagreeing with the drawer. Zero on an open sheet, because nothing has been
/// settled yet — the sheet's own running difference is a client-side reading of lines it has in hand.
/// </param>
public sealed record VaultCountSummaryDto(
    int Id,
    int VaultId,
    string VaultName,
    VaultCountStatus Status,
    string? Notes,
    DateTimeOffset StartedAt,
    DateTimeOffset? ClosedAt,
    int? StartedByUserId,
    UserDisplay StartedBy,
    int LineCount,
    int CountedLineCount,
    int DifferenceLineCount
);

/// <summary>
/// Counts on the drawers this user may work, newest first.
/// </summary>
/// <param name="Status">
/// Filtering to <see cref="VaultCountStatus.Open"/> is how the counting screen finds the sheet already
/// in progress — a drawer has at most one, guaranteed by a filtered unique index.
/// </param>
public sealed record GetVaultCountsQuery : QueryParamsBase, IQuery<PaginatedList<VaultCountSummaryDto>>, ITenantScoped
{
    public int? VaultId { get; init; }

    public VaultCountStatus? Status { get; init; }
}

internal sealed class GetVaultCountsQueryHandler(IApplicationDbContext context, ICurrentUser currentUser)
    : IQueryHandler<GetVaultCountsQuery, PaginatedList<VaultCountSummaryDto>>
{
    public async Task<Result<PaginatedList<VaultCountSummaryDto>>> Handle(
        GetVaultCountsQuery request,
        CancellationToken cancellationToken
    )
    {
        // Composed rather than materialised: the tenant filter does not narrow to a drawer, so without
        // this every seller reads every count in the tenant and nothing in the response says so.
        var reachable = context.Vaults.OfAnyKind().Accessible(currentUser).Select(v => v.Id);

        var page = await context
            .VaultCounts.AsNoTracking()
            .Where(c => reachable.Contains(c.VaultId))
            .WhereIf(request.VaultId, c => c.VaultId == request.VaultId!.Value)
            .WhereIf(request.Status, c => c.Status == request.Status!.Value)
            .OrderByDescending(c => c.StartedAt)
            .ThenByDescending(c => c.Id)
            .Select(c => new
            {
                c.Id,
                c.VaultId,
                VaultName = c.Vault!.Name,
                c.Status,
                c.Notes,
                c.StartedAt,
                c.ClosedAt,
                c.CreatedBy,
                // One pass over the sheet's lines instead of three. EF emits this as a single OUTER
                // APPLY computing all three counts together; written as three `Lines.Count(...)` in the
                // projection it was three correlated subqueries per row, over a table whose only index
                // is the unique one — so three partial scans, times a page of up to 150.
                //
                // Null when the sheet has no lines at all: GROUP BY returns no row to group.
                Stats = c
                    .Lines.GroupBy(_ => 1)
                    .Select(g => new
                    {
                        All = g.Count(),
                        Counted = g.Count(l => l.CountedQuantity != null),
                        Differing = g.Count(l => l.Difference != null && l.Difference != 0m),
                    })
                    .FirstOrDefault(),
            })
            .PageByAsync(request, cancellationToken);

        var names = await context.Users.ResolveAsync(page.Items.Select(i => i.CreatedBy), cancellationToken);

        return Result.Success(
            page.Map(row => new VaultCountSummaryDto(
                row.Id,
                row.VaultId,
                row.VaultName,
                row.Status,
                row.Notes,
                row.StartedAt,
                row.ClosedAt,
                row.CreatedBy,
                // Resolved after materialisation — a name lives behind the soft-delete filter and
                // cannot be joined above without dropping sheets opened by someone who has since left.
                names.Get(row.CreatedBy),
                row.Stats?.All ?? 0,
                row.Stats?.Counted ?? 0,
                row.Stats?.Differing ?? 0
            ))
        );
    }
}
