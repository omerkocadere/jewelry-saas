using KuyumSmart.Application.Common.Interfaces.Services;
using KuyumSmart.Application.Vaults.Common;
using KuyumSmart.Domain.Vaults;

namespace KuyumSmart.Application.Vaults.GetVaultSummary;

/// <summary>One drawer and what is in it.</summary>
public sealed record GetVaultSummaryQuery(int VaultId) : IQuery<VaultSummaryDto>, ITenantScoped;

internal sealed class GetVaultSummaryQueryHandler(
    IApplicationDbContext context,
    ICurrentUser currentUser,
    IGoldCoinCatalog coinCatalog
)
    : IQueryHandler<GetVaultSummaryQuery, VaultSummaryDto>
{
    public async Task<Result<VaultSummaryDto>> Handle(GetVaultSummaryQuery request, CancellationToken cancellationToken)
    {
        var vault = await context
            .Vaults.AsNoTracking()
            .Include(v => v.Balances)
            .Include(v => v.Store)
            .Include(v => v.AssignedUsers)
            .FirstOrDefaultAsync(v => v.Id == request.VaultId, cancellationToken);

        if (vault is null)
            return Result.Failure<VaultSummaryDto>(VaultErrors.NotFound(request.VaultId));

        // Reading a closed drawer is allowed — its history is why it was closed rather than deleted.
        // Being assigned to it is not: the tenant filter stops at the tenant, and without this every
        // seller in the shop can read every drawer in it.
        if (!currentUser.IsAnyAdmin && !vault.IsAssignedTo(currentUser.UserId))
            return Result.Failure<VaultSummaryDto>(VaultErrors.NotAssigned);

        var summaries = await VaultSummaryMapper.MapAsync([vault], context, coinCatalog, cancellationToken);

        return Result.Success(summaries[0]);
    }
}
