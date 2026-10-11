using KuyumSmart.Application.Valuables.Common;
using KuyumSmart.Application.Vaults.Common;
using KuyumSmart.Application.VaultTransfers.Common;
using KuyumSmart.Domain.Vaults;

namespace KuyumSmart.Application.VaultTransfers.GetDetail;

/// <summary>One transfer, every line on it, and what this reader may do with it.</summary>
public sealed record GetVaultTransferQuery(int TransferId) : IQuery<VaultTransferDto>, ITenantScoped;

internal sealed class GetVaultTransferQueryHandler(
    IApplicationDbContext context,
    ICurrentUser currentUser,
    Valuer valuer
) : IQueryHandler<GetVaultTransferQuery, VaultTransferDto>
{
    public async Task<Result<VaultTransferDto>> Handle(
        GetVaultTransferQuery request,
        CancellationToken cancellationToken
    )
    {
        var reachable = context.Vaults.OfAnyKind().Accessible(currentUser).Select(v => v.Id);

        var row = await context
            .VaultTransfers.AsNoTracking()
            .Where(t => t.Id == request.TransferId)
            .Select(t => new
            {
                Row = new VaultTransferRow(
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
                    reachable.Contains(t.TargetVaultId),
                    t.Items.Select(i => new VaultTransferLineRow(
                            i.Kind,
                            i.Currency,
                            i.Purity,
                            i.GoldCoinId,
                            i.Quantity
                        ))
                        .ToList()
                ),
                MayRead = reachable.Contains(t.SourceVaultId) || reachable.Contains(t.TargetVaultId),
            })
            .FirstOrDefaultAsync(cancellationToken);

        if (row is null)
            return Result.Failure<VaultTransferDto>(VaultTransferErrors.NotFound(request.TransferId));

        // Forbidden rather than not-found, for the same reason a drawer is: the transfer is a real
        // thing the staff talk about, and "no such transfer" sends a seller looking for a bug instead
        // of to their manager. Tenant isolation is a different question, already settled by the filter.
        if (!row.MayRead)
            return Result.Failure<VaultTransferDto>(VaultErrors.NotAssigned);

        var mapped = await VaultTransferMapper.MapAsync([row.Row], context, valuer, currentUser, cancellationToken);

        return Result.Success(mapped[row.Row.Id]);
    }
}
