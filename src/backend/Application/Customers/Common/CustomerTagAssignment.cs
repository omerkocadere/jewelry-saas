using KuyumSmart.Domain.Customers;

namespace KuyumSmart.Application.Customers.Common;

/// <summary>
/// The single writer for "which tags are on this customer".
/// </summary>
/// <remarks>
/// Three screens set tags — the create form, the edit form and the chip editor on the customer card
/// — and a second copy of this would be the one that forgot to check the tags belong to the tenant.
/// </remarks>
internal static class CustomerTagAssignment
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
        Customer customer,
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
                .CustomerTags.Where(t => wanted.Contains(t.Id))
                .Select(t => t.Id)
                .ToListAsync(cancellationToken);

            if (known.Count != wanted.Count)
                return Result.Failure(CustomerErrors.TagNotFound(wanted.Except(known).First()));
        }

        var current = customer.TagLinks.Select(l => l.CustomerTagId).ToHashSet();

        foreach (var link in customer.TagLinks.Where(l => !wanted.Contains(l.CustomerTagId)).ToList())
            customer.TagLinks.Remove(link);

        foreach (var tagId in wanted.Where(id => !current.Contains(id)))
            customer.TagLinks.Add(new CustomerTagLink { CustomerTagId = tagId });

        return Result.Success();
    }
}
