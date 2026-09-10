using KuyumSmart.Application.Common.Interfaces.Services;
using KuyumSmart.Application.Common.UserNames;
using KuyumSmart.Application.Vaults.Common;
using KuyumSmart.Application.VaultTransfers.Common;
using KuyumSmart.Domain.Valuables;
using KuyumSmart.Domain.Vaults;

namespace KuyumSmart.Application.VaultTransfers.GetList;

/// <summary>
/// Transfers touching the drawers this user may work, newest first.
/// </summary>
/// <param name="VaultId">
/// Narrows to one drawer, either end of it. Left null the list covers every drawer the user reaches,
/// which is what the "bekleyenler" screen wants — a seller who works three drawers has one list, not
/// three.
/// </param>
public sealed record GetVaultTransfersQuery : QueryParamsBase, IQuery<PaginatedList<VaultTransferDto>>, ITenantScoped
{
    public int? VaultId { get; init; }

    public VaultTransferStatus? Status { get; init; }

    public DateTimeOffset? From { get; init; }

    public DateTimeOffset? To { get; init; }
}

internal sealed class GetVaultTransfersQueryHandler(
    IApplicationDbContext context,
    ICurrentUser currentUser,
    IGoldCoinCatalog coinCatalog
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

        var query = context
            .VaultTransfers.AsNoTracking()
            .Where(t => reachable.Contains(t.SourceVaultId) || reachable.Contains(t.TargetVaultId))
            .WhereIf(
                request.VaultId,
                t => t.SourceVaultId == request.VaultId!.Value || t.TargetVaultId == request.VaultId.Value
            )
            .WhereIf(request.Status, t => t.Status == request.Status!.Value)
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
                t.Items.Select(i => new VaultTransferLineRow(i.Kind, i.Currency, i.Purity, i.GoldCoinId, i.Quantity))
                    .ToList()
            ))
            .PageByAsync(request, cancellationToken);

        var mapped = await VaultTransferMapper.MapAsync(page.Items, context, coinCatalog, cancellationToken);

        return Result.Success(page.Map(row => mapped[row.Id]));
    }
}
