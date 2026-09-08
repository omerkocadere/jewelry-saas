using KuyumSmart.Domain.Valuables;
using KuyumSmart.Domain.Vaults;

namespace KuyumSmart.Application.Vaults.Common;

/// <summary>Finds the live position row for one valuable, opening it the first time.</summary>
internal static class VaultPositions
{
    /// <summary>
    /// The tenant's <see cref="VaultAssetPosition"/> for <paramref name="asset"/>, added to the change
    /// tracker if the shop has never held any.
    /// </summary>
    /// <remarks>
    /// <para><b>Two writers, one lookup.</b> The drawer's writer advances this row as it posts;
    /// the command that declares a cost anchor moves it to what was declared. A second spelling of
    /// "find or open" would be a second place to compare the four discriminator columns, and getting
    /// that wrong does not fail — it opens a duplicate row, splitting the position in two so that
    /// neither half reconciles with the drawers.</para>
    ///
    /// <para><b><c>Local</c> first.</b> Within one unit of work the row may already be tracked and
    /// unsaved; a database read would miss it and add a second against the unique index.</para>
    /// </remarks>
    public static async Task<VaultAssetPosition> ForAsync(
        IApplicationDbContext context,
        ValuableRef asset,
        CancellationToken cancellationToken
    )
    {
        var position =
            context.VaultAssetPositions.Local.FirstOrDefault(p => p.Asset == asset)
            ?? await context.VaultAssetPositions.FirstOrDefaultAsync(
                p =>
                    p.Kind == asset.Kind
                    && p.Currency == asset.Currency
                    && p.Purity == asset.Purity
                    && p.GoldCoinId == asset.GoldCoinId,
                cancellationToken
            );

        if (position is not null)
            return position;

        position = VaultAssetPosition.Open(asset);
        context.VaultAssetPositions.Add(position);

        return position;
    }
}
