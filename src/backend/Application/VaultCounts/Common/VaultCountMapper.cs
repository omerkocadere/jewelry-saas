using KuyumSmart.Application.Common.UserNames;
using KuyumSmart.Application.Vaults.Common;
using KuyumSmart.Domain.Valuables;
using KuyumSmart.Domain.Vaults;

namespace KuyumSmart.Application.VaultCounts.Common;

/// <summary>
/// Turns loaded count sheets into what the counting screen and the difference report show.
/// </summary>
/// <remarks>
/// One copy for both, so the sheet a seller fills in and the report their manager reads cannot
/// disagree about a gram total — they are the same figures, read an hour apart.
/// </remarks>
internal static class VaultCountMapper
{
    public static async Task<Dictionary<int, VaultCountDto>> MapAsync(
        IReadOnlyCollection<VaultCount> counts,
        IApplicationDbContext context,
        IGoldCoinCatalog coinCatalog,
        CancellationToken cancellationToken
    )
    {
        if (counts.Count == 0)
            return [];

        var coins = await coinCatalog.AllAsync(cancellationToken);

        var vaultIds = counts.Select(c => c.VaultId).Distinct().ToList();
        var vaultNames = await context
            .Vaults.AsNoTracking()
            .OfAnyKind()
            .Where(v => vaultIds.Contains(v.Id))
            .ToDictionaryAsync(v => v.Id, v => v.Name, cancellationToken);

        // Resolved separately, with the soft-delete filter lifted: a sheet opened by someone who has
        // since left must still say who opened it.
        var names = await context.Users.ResolveAsync(
            counts.SelectMany(c => new[] { c.CreatedBy, c.ClosedByUserId }),
            cancellationToken
        );

        return counts.ToDictionary(
            c => c.Id,
            c => Map(c, vaultNames.GetValueOrDefault(c.VaultId, string.Empty), coins, names)
        );
    }

    private static VaultCountDto Map(
        VaultCount count,
        string vaultName,
        IReadOnlyDictionary<int, GoldCoin> coins,
        UserNameLookup names
    ) =>
        new(
            count.Id,
            count.VaultId,
            vaultName,
            count.Status,
            count.Notes,
            count.StartedAt,
            count.ClosedAt,
            count.CreatedBy,
            names.Get(count.CreatedBy),
            count.ClosedByUserId,
            count.ClosedByUserId is null ? null : names.Get(count.ClosedByUserId),
            [
                .. count
                    .Lines.OrderBy(l => l.Kind)
                    .ThenBy(l => l.Id)
                    .Select(l => new VaultCountLineDto(
                        l.Id,
                        ValuableRefDto.From(l.Asset),
                        l.ExpectedQuantity,
                        l.CountedQuantity,
                        l.AppliedDifference,
                        // The counted figure once there is one, the expected figure until then — so the
                        // headline gram total means something before every row is filled in.
                        PureMetal.GoldOf(l.Asset, l.CountedQuantity ?? l.ExpectedQuantity, coins)
                    )),
            ]
        );
}
