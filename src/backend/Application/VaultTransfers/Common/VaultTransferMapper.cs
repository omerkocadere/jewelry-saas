using KuyumSmart.Application.Common.UserNames;
using KuyumSmart.Application.Vaults.Common;
using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Valuables;
using KuyumSmart.Domain.Vaults;

namespace KuyumSmart.Application.VaultTransfers.Common;

/// <summary>One transfer line, as the database can project it.</summary>
/// <remarks>
/// The four discriminator columns rather than a <see cref="ValuableRef"/>: <c>AssetKey</c> is a switch
/// over them that SQL could only express as a CASE chain nobody would keep in step, so the key is
/// filled after materialisation from the one implementation.
/// </remarks>
internal sealed record VaultTransferLineRow(
    ValuableKind Kind,
    SettlementUnit? Currency,
    Karat? Purity,
    int? GoldCoinId,
    decimal Quantity
);

/// <summary>One transfer, as the database can project it.</summary>
internal sealed record VaultTransferRow(
    int Id,
    VaultTransferStatus Status,
    int SourceVaultId,
    string SourceVaultName,
    int TargetVaultId,
    string TargetVaultName,
    string? Description,
    DateTimeOffset OccurredAt,
    DateTimeOffset Created,
    int? InitiatedByUserId,
    int? ReviewedByUserId,
    DateTimeOffset? ReviewedAt,
    string? ReviewNote,
    IReadOnlyList<VaultTransferLineRow> Items
);

/// <summary>
/// Turns projected transfer rows into what the list and the detail screen show.
/// </summary>
/// <remarks>
/// One copy for both, so the two cannot disagree about a transfer's fine-gram total — a jeweler taps
/// from the list straight into the detail and reads the same figure twice.
/// </remarks>
internal static class VaultTransferMapper
{
    public static async Task<Dictionary<int, VaultTransferDto>> MapAsync(
        IReadOnlyCollection<VaultTransferRow> rows,
        IApplicationDbContext context,
        CancellationToken cancellationToken
    )
    {
        if (rows.Count == 0)
            return [];

        // The whole catalog rather than only the ids in hand: a handful of global rows, and filtering
        // it per page would be a query per screen for nothing.
        var coins = await context.GoldCoins.AsNoTracking().ToDictionaryAsync(c => c.Id, cancellationToken);

        // Names are resolved separately, with the soft-delete filter lifted: a transfer started by
        // someone who has since left must still say who started it.
        var names = await context.Users.ResolveAsync(
            rows.SelectMany(r => new[] { r.InitiatedByUserId, r.ReviewedByUserId }),
            cancellationToken
        );

        return rows.ToDictionary(r => r.Id, r => Map(r, coins, names));
    }

    private static VaultTransferDto Map(
        VaultTransferRow row,
        IReadOnlyDictionary<int, GoldCoin> coins,
        UserNameLookup names
    )
    {
        var items = row
            .Items.Select(i =>
            {
                var asset = ValuableRef.From(i.Kind, i.Currency, i.Purity, i.GoldCoinId);

                return new VaultTransferItemDto(
                    ValuableRefDto.From(asset),
                    i.Quantity,
                    PureMetal.GoldOf(asset, i.Quantity, coins)
                );
            })
            .ToList();

        return new VaultTransferDto(
            row.Id,
            row.Status,
            row.SourceVaultId,
            row.SourceVaultName,
            row.TargetVaultId,
            row.TargetVaultName,
            row.Description,
            row.OccurredAt,
            row.Created,
            row.InitiatedByUserId,
            names.Get(row.InitiatedByUserId),
            row.ReviewedByUserId,
            row.ReviewedByUserId is null ? null : names.Get(row.ReviewedByUserId),
            row.ReviewedAt,
            row.ReviewNote,
            items.Count,
            items.Sum(i => i.PureGoldGrams),
            items
        );
    }
}
