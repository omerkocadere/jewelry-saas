using KuyumSmart.Application.Common.Interfaces.Services;
using KuyumSmart.Application.VaultCounts.Common;
using KuyumSmart.Application.Vaults.Common;
using KuyumSmart.Domain.Vaults;

namespace KuyumSmart.Application.VaultCounts.GetDetail;

/// <summary>One count sheet and every line on it — the counting screen and the difference report.</summary>
public sealed record GetVaultCountQuery(int CountId) : IQuery<VaultCountDto>, ITenantScoped;

internal sealed class GetVaultCountQueryHandler(
    IApplicationDbContext context,
    ICurrentUser currentUser,
    IGoldCoinCatalog coinCatalog
)
    : IQueryHandler<GetVaultCountQuery, VaultCountDto>
{
    public async Task<Result<VaultCountDto>> Handle(GetVaultCountQuery request, CancellationToken cancellationToken)
    {
        var count = await context
            .VaultCounts.AsNoTracking()
            .Include(c => c.Lines)
            .FirstOrDefaultAsync(c => c.Id == request.CountId, cancellationToken);

        if (count is null)
            return Result.Failure<VaultCountDto>(VaultCountErrors.NotFound(request.CountId));

        // Reading is checked against the drawer's assignment rather than VaultCountAccess: a closed
        // drawer's past counts must stay readable, and FindWritableAsync refuses an inactive one.
        var mayRead = await context
            .Vaults.AsNoTracking()
            .Accessible(currentUser)
            .AnyAsync(v => v.Id == count.VaultId, cancellationToken);

        if (!mayRead)
            return Result.Failure<VaultCountDto>(VaultErrors.NotAssigned);

        var mapped = await VaultCountMapper.MapAsync([count], context, coinCatalog, cancellationToken);

        return Result.Success(mapped[count.Id]);
    }
}
