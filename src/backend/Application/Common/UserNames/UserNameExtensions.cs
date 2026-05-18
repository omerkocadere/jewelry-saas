namespace KuyumSmart.Application.Common.UserNames;

internal static class UserNameExtensions
{
    /// <summary>
    /// Fetches first/last names for a set of nullable user IDs in a single query.
    /// Returns an empty dictionary when the input set is empty.
    /// </summary>
    internal static async Task<Dictionary<int, (string? FirstName, string? LastName)>> GetNamesAsync(
        this IQueryable<IUser> users,
        IEnumerable<int?> userIds,
        CancellationToken cancellationToken = default
    )
    {
        var ids = userIds.Where(id => id.HasValue).Select(id => id!.Value).Distinct().ToList();

        if (ids.Count == 0)
            return [];

        return await users
            .Where(u => ids.Contains(u.Id))
            .Select(u => new
            {
                u.Id,
                u.FirstName,
                u.LastName,
            })
            .ToDictionaryAsync(u => u.Id, u => ((string?)u.FirstName, (string?)u.LastName), cancellationToken);
    }

    /// <summary>
    /// Fills <see cref="IAuditUserNames.CreatedByFullName"/> and <see cref="IAuditUserNames.LastModifiedByFullName"/>
    /// on each item using the pre-fetched name dictionary.
    /// </summary>
    internal static void EnrichUserNames<T>(
        this Dictionary<int, (string? FirstName, string? LastName)> userNames,
        IEnumerable<T> items
    )
        where T : IAuditUserNames
    {
        foreach (var dto in items)
        {
            if (dto.CreatedBy.HasValue && userNames.TryGetValue(dto.CreatedBy.Value, out var cu))
                dto.CreatedByFullName = $"{cu.FirstName} {cu.LastName}".Trim();

            if (dto.LastModifiedBy.HasValue && userNames.TryGetValue(dto.LastModifiedBy.Value, out var lu))
                dto.LastModifiedByFullName = $"{lu.FirstName} {lu.LastName}".Trim();
        }
    }
}
