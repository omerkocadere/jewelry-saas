using KuyumSmart.Application.Valuables.Common;
using KuyumSmart.Application.Vaults.Common;
using KuyumSmart.Domain.Vaults;

namespace KuyumSmart.Application.Vaults.GetMyVaults;

/// <summary>
/// Every drawer this user may work, with what is in each measured in has — the Kasa screen.
/// </summary>
/// <remarks>
/// <para>Answers in one round trip on purpose. This is the screen a jeweler opens at the counter with
/// a customer waiting, and a list that then fetches each drawer's contents is a list that is still
/// loading when they need it.</para>
///
/// <para>Not cacheable. Every collection, every sale and every transfer changes it, the cash on it
/// moves with the has rate, and a drawer figure that is thirty seconds stale is one a seller will act
/// on. The counter reads it too, to know what the drawer can still hand out.</para>
/// </remarks>
public sealed record GetMyVaultsQuery : IQuery<IReadOnlyList<VaultSummaryDto>>, ITenantScoped;

internal sealed class GetMyVaultsQueryHandler(
    IApplicationDbContext context,
    ICurrentUser currentUser,
    Valuer valuer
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
            // "Kasamda ne var" is a question about what a person can open and count, and an admin —
            // who reaches every vault in the tenant — would otherwise find the shop's bank balances on
            // the counter screen, beside the çeyrek. What is at the bank has its own screen.
            .Drawers()
            .Where(v => v.IsActive)
            .Include(v => v.Store)
            .OrderBy(v => v.Name)
            .ToListAsync(cancellationToken);

        var summaries = await VaultSummaryMapper.MapAsync(vaults, context, valuer, cancellationToken);

        return Result.Success(summaries);
    }
}
