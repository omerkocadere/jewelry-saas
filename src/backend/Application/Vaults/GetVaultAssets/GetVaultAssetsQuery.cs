using KuyumSmart.Application.Vaults.Common;

namespace KuyumSmart.Application.Vaults.GetVaultAssets;

/// <summary>
/// Every valuable the drawers a history covers have ever held — the history screen's picker.
/// </summary>
/// <remarks>
/// <para><b>Read off <c>VaultBalances</c>, not scanned out of the movements.</b> <c>VaultPosting</c>
/// is the drawer's single writer and opens a balance row for any valuable it has never seen, and a row
/// that reaches zero is kept rather than deleted — so this table already <i>is</i> the complete set.
/// One seek on the unique index over the four discriminator columns, instead of a DISTINCT over a
/// drawer's whole history.</para>
///
/// <para><b>Zero rows are kept</b>, unlike <c>VaultSummaryDto.Holdings</c>, which drops them so a
/// phone card is not padded with "0 çeyrek". The question here is the opposite one:
/// which valuables can I look through the history of — and an emptied row is usually the one somebody
/// is hunting, because "nereye gitti" is what sends them to this screen.</para>
///
/// <para><b>Not cacheable.</b> It changes on every movement, it costs one seek, and a stale picker
/// beside a live movement list is exactly the inconsistency this screen exists to remove.</para>
///
/// <para><b>Which drawers is <see cref="VaultScope"/>'s answer</b> — one vault, one store's drawers, or
/// every drawer the reader may work. A valuable held in several is one option, its quantity the sum:
/// what the covered drawers hold of it together, which is what the history's "şu an kasada" line says
/// beside a picked valuable.</para>
/// </remarks>
public sealed record GetVaultAssetsQuery(int? VaultId = null, int? StoreId = null)
    : IQuery<IReadOnlyList<VaultAssetOptionDto>>,
        ITenantScoped,
        IVaultScope;

internal sealed class GetVaultAssetsQueryHandler(
    IApplicationDbContext context,
    ICurrentUser currentUser
) : IQueryHandler<GetVaultAssetsQuery, IReadOnlyList<VaultAssetOptionDto>>
{
    public async Task<Result<IReadOnlyList<VaultAssetOptionDto>>> Handle(
        GetVaultAssetsQuery request,
        CancellationToken cancellationToken
    )
    {
        var scope = await VaultScope.ResolveAsync(context, currentUser, request, cancellationToken);

        if (scope.IsFailure)
            return Result.Failure<IReadOnlyList<VaultAssetOptionDto>>(scope.Error);

        var vaultIds = scope.Value;

        var balances = await context
            .VaultBalances.AsNoTracking()
            .Where(b => vaultIds.Contains(b.VaultId))
            .ToListAsync(cancellationToken);

        // Ordered the way VaultSummaryMapper orders a drawer card, so the picker and the card list a
        // shop's valuables in the same sequence.
        IReadOnlyList<VaultAssetOptionDto> options =
        [
            .. balances
                .GroupBy(b => b.Asset)
                .Select(g => new VaultAssetOptionDto(ValuableRefDto.From(g.Key), g.Sum(b => b.Quantity)))
                .OrderBy(o => o.Asset.Kind)
                .ThenBy(o => o.Asset.AssetKey, StringComparer.Ordinal),
        ];

        return Result.Success(options);
    }
}
