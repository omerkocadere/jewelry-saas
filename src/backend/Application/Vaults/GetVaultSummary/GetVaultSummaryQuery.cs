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
        // The one read rule, asked the one way. It was spelled out here and again in the movements
        // handler, and the two had already drifted on which error a missing drawer returns.
        var readable = await VaultAccess.EnsureReadableAsync(context, currentUser, request.VaultId, cancellationToken);

        if (readable.IsFailure)
            return Result.Failure<VaultSummaryDto>(readable.Error);

        var vault = await context
            .Vaults.AsNoTracking()
            .Include(v => v.Balances)
            .Include(v => v.Store)
            .FirstOrDefaultAsync(v => v.Id == request.VaultId, cancellationToken);

        // Reachable a moment ago and gone now: a delete landed between the two queries. Not an error
        // worth its own message — the drawer is not there, which is what NotFound says.
        if (vault is null)
            return Result.Failure<VaultSummaryDto>(VaultErrors.NotFound(request.VaultId));

        var summaries = await VaultSummaryMapper.MapAsync([vault], context, coinCatalog, cancellationToken);

        return Result.Success(summaries[0]);
    }
}
