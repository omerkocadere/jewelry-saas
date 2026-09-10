using KuyumSmart.Application.Common.Interfaces.Services;
using KuyumSmart.Application.Vaults.Common;
using KuyumSmart.Domain.Valuables;
using KuyumSmart.Domain.Vaults;

namespace KuyumSmart.Application.Vaults.GetVaultAssets;

/// <summary>
/// Every valuable one drawer has ever held — the history screen's picker.
/// </summary>
/// <remarks>
/// <para><b>Read off <c>VaultBalances</c>, not scanned out of the movements.</b> <c>VaultPosting</c>
/// is the drawer's single writer and opens a balance row for any valuable it has never seen, and a row
/// that reaches zero is kept rather than deleted — so this table already <i>is</i> the complete set.
/// One seek on the unique index over the four discriminator columns, instead of a DISTINCT over a
/// drawer's whole history.</para>
///
/// <para><b>Zero rows are kept and cash is kept</b>, unlike <c>VaultSummaryDto.Balances</c>, which
/// drops both so a phone card is not padded with "0 çeyrek". The question here is the opposite one:
/// which valuables can I look through the history of — and an emptied row is usually the one somebody
/// is hunting, because "nereye gitti" is what sends them to this screen.</para>
///
/// <para><b>Not cacheable.</b> It changes on every movement, it costs one seek, and a stale picker
/// beside a live movement list is exactly the inconsistency this screen exists to remove.</para>
/// </remarks>
public sealed record GetVaultAssetsQuery(int VaultId) : IQuery<IReadOnlyList<VaultAssetOptionDto>>, ITenantScoped;

internal sealed class GetVaultAssetsQueryHandler(
    IApplicationDbContext context,
    ICurrentUser currentUser,
    IGoldCoinCatalog coinCatalog
) : IQueryHandler<GetVaultAssetsQuery, IReadOnlyList<VaultAssetOptionDto>>
{
    public async Task<Result<IReadOnlyList<VaultAssetOptionDto>>> Handle(
        GetVaultAssetsQuery request,
        CancellationToken cancellationToken
    )
    {
        var readable = await VaultAccess.EnsureReadableAsync(context, currentUser, request.VaultId, cancellationToken);

        if (readable.IsFailure)
            return Result.Failure<IReadOnlyList<VaultAssetOptionDto>>(readable.Error);

        var balances = await context
            .VaultBalances.AsNoTracking()
            .Where(b => b.VaultId == request.VaultId)
            .ToListAsync(cancellationToken);

        var coins = await coinCatalog.AllAsync(cancellationToken);

        // Ordered the way VaultSummaryMapper orders a drawer card, so the picker and the card list a
        // shop's valuables in the same sequence. The fine figures are recomputed here rather than
        // stored, for the same reason they are there: a corrected coin weight fixes every screen at
        // once.
        IReadOnlyList<VaultAssetOptionDto> options =
        [
            .. balances
                .Select(b => new VaultAssetOptionDto(
                    ValuableRefDto.From(b.Asset),
                    b.Quantity,
                    // One row's own metal, asked of PureMetal directly. VaultHoldings is a fold; handing
                    // it a one-element list pays for the aggregation machinery — a dictionary and an
                    // array per row — to aggregate nothing.
                    PureMetal.GoldOf(b.Asset, b.Quantity, coins),
                    PureMetal.SilverOf(b.Asset, b.Quantity)
                ))
                .OrderBy(o => o.Asset.Kind)
                .ThenBy(o => o.Asset.AssetKey, StringComparer.Ordinal),
        ];

        return Result.Success(options);
    }
}
