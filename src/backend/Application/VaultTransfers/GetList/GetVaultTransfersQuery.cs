using KuyumSmart.Application.Common.UserNames;
using KuyumSmart.Application.Valuables.Common;
using KuyumSmart.Application.Vaults.Common;
using KuyumSmart.Application.VaultTransfers.Common;
using KuyumSmart.Domain.Vaults;

namespace KuyumSmart.Application.VaultTransfers.GetList;

/// <summary>
/// Transfers touching the drawers this user may work, newest first.
/// </summary>
/// <param name="SourceVaultId">
/// Narrows to the drawers value left from, and <paramref name="TargetVaultId"/> to the ones it went to —
/// two filters rather than one "either end", because the screen asks "from where" and "to where"
/// separately, as the product transfers screen asks of its stores. Left null the list covers every
/// drawer the user reaches: a seller who works three drawers has one list, not three.
/// </param>
/// <param name="InitiatedByUserIds">
/// Who started the transfer, any of these. Empty or null is no filter, never "nobody".
/// </param>
/// <param name="ReviewedByUserIds">
/// Who accepted, refused or took it back, any of these. A transfer still pending has no reviewer and is
/// left out once one is named.
/// </param>
/// <param name="AwaitingMyReview">
/// Only the pending transfers this user may accept or refuse: they work the target drawer (or are an
/// admin) and did not start it themselves — the same three facts <c>ReviewVaultTransferCommand</c>
/// decides on, so the menu's badge never counts one the review would refuse. An admin may accept their
/// own, as the review allows. The rule is <see cref="VaultTransferAccess.ReviewRefusal"/>, said here once
/// more in SQL because a page and its count are cut by the database: every row it keeps carries
/// <see cref="VaultTransferDto.CanReview"/>, and a test holds the two to each other.
/// </param>
public sealed record GetVaultTransfersQuery : QueryParamsBase, IQuery<PaginatedList<VaultTransferDto>>, ITenantScoped
{
    public int? SourceVaultId { get; init; }

    public int? TargetVaultId { get; init; }

    public VaultTransferStatus? Status { get; init; }

    public DateTimeOffset? From { get; init; }

    public DateTimeOffset? To { get; init; }

    // Multi-select filters — null or empty array means "no filter".
    public int[]? InitiatedByUserIds { get; init; }

    public int[]? ReviewedByUserIds { get; init; }

    /// <remarks>Nullable so the client may leave it out: a plain bool is a required field in the contract.</remarks>
    public bool? AwaitingMyReview { get; init; }
}

internal sealed class GetVaultTransfersQueryHandler(
    IApplicationDbContext context,
    ICurrentUser currentUser,
    Valuer valuer
) : IQueryHandler<GetVaultTransfersQuery, PaginatedList<VaultTransferDto>>
{
    public async Task<Result<PaginatedList<VaultTransferDto>>> Handle(
        GetVaultTransfersQuery request,
        CancellationToken cancellationToken
    )
    {
        // The drawers this user reaches, resolved once and composed into the query rather than
        // materialised: the tenant filter does not narrow to a drawer, so without this every seller
        // reads every transfer in the tenant and nothing in the response says so.
        var reachable = context.Vaults.OfAnyKind().Accessible(currentUser).Select(v => v.Id);

        var toExclusive = request.To?.EndOfDayExclusive();
        var userId = currentUser.UserId;
        var isAdmin = currentUser.IsAnyAdmin;

        var query = context
            .VaultTransfers.AsNoTracking()
            .Where(t => reachable.Contains(t.SourceVaultId) || reachable.Contains(t.TargetVaultId))
            .WhereIf(request.SourceVaultId, t => t.SourceVaultId == request.SourceVaultId!.Value)
            .WhereIf(request.TargetVaultId, t => t.TargetVaultId == request.TargetVaultId!.Value)
            .WhereIf(request.Status, t => t.Status == request.Status!.Value)
            .WhereIf(request.InitiatedByUserIds, t => request.InitiatedByUserIds!.Contains(t.CreatedBy!.Value))
            .WhereIf(request.ReviewedByUserIds, t => request.ReviewedByUserIds!.Contains(t.ReviewedByUserId!.Value))
            // `reachable` is VaultAccess's own rule, so "I work the target" is not restated here.
            .WhereIf(
                // `is true`, not the nullable overload: that one would filter on an explicit false too.
                request.AwaitingMyReview
                    is true,
                t =>
                    t.Status == VaultTransferStatus.Pending
                    && reachable.Contains(t.TargetVaultId)
                    && (isAdmin || t.CreatedBy != userId)
            )
            .WhereIf(request.From, t => t.OccurredAt >= request.From!.Value)
            .WhereIf(toExclusive, t => t.OccurredAt < toExclusive!.Value);

        var page = await query
            .OrderByDescending(t => t.OccurredAt)
            .ThenByDescending(t => t.Id)
            .Select(t => new VaultTransferRow(
                t.Id,
                t.Status,
                t.SourceVaultId,
                t.SourceVault!.Name,
                t.TargetVaultId,
                t.TargetVault!.Name,
                t.Description,
                t.OccurredAt,
                t.Created,
                t.CreatedBy,
                t.ReviewedByUserId,
                t.ReviewedAt,
                t.ReviewNote,
                // Answered with the row: what the reader may do with each transfer needs it, and a read
                // per row would be the page's size in round trips.
                reachable.Contains(t.TargetVaultId),
                t.Items.Select(i => new VaultTransferLineRow(i.Kind, i.Currency, i.Purity, i.GoldCoinId, i.Quantity))
                    .ToList()
            ))
            .PageByAsync(request, cancellationToken);

        var mapped = await VaultTransferMapper.MapAsync(page.Items, context, valuer, currentUser, cancellationToken);

        return Result.Success(page.Map(row => mapped[row.Id]));
    }
}
