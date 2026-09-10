using KuyumSmart.Application.Common.Interfaces.Services;
using KuyumSmart.Application.Vaults.Common;
using KuyumSmart.Domain.Vaults;

namespace KuyumSmart.Application.Vaults.GetMyVaults;

/// <summary>
/// Every drawer this user may work, with what is in each — the ⭐ "kasamda ne var" screen.
/// </summary>
/// <remarks>
/// <para>Answers in one round trip on purpose. This is the screen a jeweler opens at the counter with
/// a customer waiting, and a list that then fetches each drawer's contents is a list that is still
/// loading when they need it.</para>
///
/// <para>Not cacheable. Every collection, every sale and every transfer changes it, and a drawer
/// figure that is thirty seconds stale is one a seller will act on.</para>
/// </remarks>
public sealed record GetMyVaultsQuery : IQuery<IReadOnlyList<VaultSummaryDto>>, ITenantScoped;

internal sealed class GetMyVaultsQueryHandler(
    IApplicationDbContext context,
    ICurrentUser currentUser,
    IGoldCoinCatalog coinCatalog
) : IQueryHandler<GetMyVaultsQuery, IReadOnlyList<VaultSummaryDto>>
{
    public async Task<Result<IReadOnlyList<VaultSummaryDto>>> Handle(
        GetMyVaultsQuery request,
        CancellationToken cancellationToken
    )
    {
        var vaults = await context
            .Vaults.AsNoTracking()
            .Accessible(currentUser)
            // Drawers only. "Kasamda ne var" is a question about what a person can open and count, and
            // an admin — who reaches every vault in the tenant — would otherwise find the shop's bank
            // balances on the counter screen, beside the çeyrek. What is at the bank is a question for
            // Kasa Pozisyonu, which is where the shop asked for it to stay.
            .Where(v => v.Kind == VaultKind.Drawer && v.IsActive)
            .Include(v => v.Balances)
            .Include(v => v.Store)
            .OrderBy(v => v.Name)
            .ToListAsync(cancellationToken);

        var summaries = await VaultSummaryMapper.MapAsync(vaults, context, coinCatalog, cancellationToken);

        return Result.Success(summaries);
    }
}
