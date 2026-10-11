using KuyumSmart.Domain.Counterparties;

namespace KuyumSmart.Application.Counterparties.Common;

/// <summary>
/// The single writer for "which tags are on this customer".
/// </summary>
/// <remarks>
/// Three screens set tags — the create form, the edit form and the chip editor on the customer card
/// — and a second copy of this would be the one that forgot to check the tags belong to the tenant.
/// </remarks>
internal static class CounterpartyTagAssignment
{
    /// <summary>
    /// Makes <paramref name="customer"/>'s tags exactly <paramref name="tagIds"/>. Does not save.
    /// </summary>
    /// <param name="tagIds">
    /// <c>null</c> means "leave them alone" — an edit form that does not show tags must not clear
    /// them. An empty list means "remove all", which is a different instruction.
    /// </param>
    public static async Task<Result> ApplyAsync(
        IApplicationDbContext context,
        Counterparty counterparty,
        IReadOnlyList<int>? tagIds,
        CancellationToken cancellationToken
    )
    {
        if (tagIds is null)
            return Result.Success();

        var wanted = tagIds.Distinct().ToList();

        if (wanted.Count > 0)
        {
            // The global tenant filter is what makes this a tenancy check and not just a existence
            // check: another tenant's tag id simply is not in this set.
            var known = await context
                .CounterpartyTags.Where(t => wanted.Contains(t.Id))
                .Select(t => t.Id)
                .ToListAsync(cancellationToken);

            if (known.Count != wanted.Count)
                return Result.Failure(CounterpartyErrors.TagNotFound(wanted.Except(known).First()));
        }

        var current = counterparty.TagLinks.Select(l => l.CounterpartyTagId).ToHashSet();

        foreach (var link in counterparty.TagLinks.Where(l => !wanted.Contains(l.CounterpartyTagId)).ToList())
            counterparty.TagLinks.Remove(link);

        foreach (var tagId in wanted.Where(id => !current.Contains(id)))
            counterparty.TagLinks.Add(new CounterpartyTagLink { CounterpartyTagId = tagId });

        return Result.Success();
    }
}
