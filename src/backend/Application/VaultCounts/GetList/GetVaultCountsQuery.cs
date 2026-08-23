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
        var reachable = context.Vaults.Accessible(currentUser).Select(v => v.Id);

        var page = await context
            .VaultCounts.AsNoTracking()
            .Where(c => reachable.Contains(c.VaultId))
            .WhereIf(request.VaultId, c => c.VaultId == request.VaultId!.Value)
            .WhereIf(request.Status, c => c.Status == request.Status!.Value)
            .OrderByDescending(c => c.StartedAt)
            .ThenByDescending(c => c.Id)
            .Select(c => new VaultCountSummaryDto(
                c.Id,
                c.VaultId,
                c.Vault!.Name,
                c.Status,
                c.Notes,
                c.StartedAt,
                c.ClosedAt,
                c.CreatedBy,
                // Filled after materialisation — a name lives behind the soft-delete filter and cannot
                // be joined here without dropping sheets opened by someone who has since left.
                new UserDisplay(string.Empty, false),
                c.Lines.Count,
                c.Lines.Count(l => l.CountedQuantity != null),
                c.Lines.Count(l => l.AppliedDifference != null)
            ))
            .PageByAsync(request);

        var names = await context.Users.ResolveAsync(page.Items.Select(i => i.StartedByUserId), cancellationToken);

        return Result.Success(page.Map(row => row with { StartedBy = names.Get(row.StartedByUserId) }));
    }
}
