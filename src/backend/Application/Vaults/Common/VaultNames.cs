namespace KuyumSmart.Application.Vaults.Common;

/// <summary>What a screen calls a vault it only knows by id.</summary>
internal static class VaultNames
{
    /// <summary>Names for every vault given, keyed by id, in one read.</summary>
    /// <param name="vaultIds">
    /// Any mix of drawers and bank accounts. A <c>null</c> — a card booked before its tender named a
    /// terminal, the shelf, the account — is skipped rather than looked up.
    /// </param>
    /// <remarks>
    /// <para><b>A second round trip rather than a join.</b> The join would have to be an outer one: a
    /// line with no vault still has to be listed, and an inner join would drop exactly those rows —
    /// leaving a breakdown that quietly fails to add up to the total above it.</para>
    ///
    /// <para><b>Closed and removed vaults included, of either kind.</b> A drawer or an account closed
    /// since the money moved must still name itself, or a fiş, a period or a drawer's history that
    /// reconciled last week reads as landing nowhere today.</para>
    /// </remarks>
    public static async Task<Dictionary<int, string>> VaultNamesAsync(
        this IApplicationDbContext context,
        IEnumerable<int?> vaultIds,
        CancellationToken cancellationToken
    )
    {
        var ids = vaultIds.OfType<int>().Distinct().ToList();

        if (ids.Count == 0)
            return [];

        return await context
            .Vaults.AsNoTracking()
            .WithDeleted()
            .OfAnyKind()
            .Where(v => ids.Contains(v.Id))
            .Select(v => new { v.Id, v.Name })
            .ToDictionaryAsync(v => v.Id, v => v.Name, cancellationToken);
    }
}
