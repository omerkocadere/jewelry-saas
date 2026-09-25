using KuyumSmart.Domain.Users;
using KuyumSmart.Domain.Vaults;

namespace KuyumSmart.Application.Vaults.Common;

/// <summary>
/// The single writer for which users are assigned to a drawer.
/// </summary>
/// <remarks>
/// <para>Two screens set assignments — creating a drawer and editing its staff — and this table
/// <b>is</b> the authorization rule for every drawer operation (see <see cref="VaultAccess"/>). A
/// second copy would be the one that forgot to check the users belong to the tenant, which hands a
/// drawer to somebody in another shop.</para>
///
/// <para><c>null</c> means "leave the assignments alone"; an empty list means "remove them all". The
/// distinction matters: an edit form that does not show staff must not silently clear them.</para>
/// </remarks>
internal static class VaultAssignment
{
    /// <param name="tenantId">
    /// The caller's own tenant, from auth claims. Never from the request — this is the value that
    /// decides whose staff may be handed a drawer.
    /// </param>
    public static async Task<Result> ApplyAsync(
        IApplicationDbContext context,
        int tenantId,
        int vaultId,
        IReadOnlyList<int>? userIds,
        TimeProvider timeProvider,
        CancellationToken cancellationToken
    )
    {
        if (userIds is null)
            return Result.Success();

        var requested = userIds.Distinct().ToList();

        var existing = await context.VaultUsers.Where(vu => vu.VaultId == vaultId).ToListAsync(cancellationToken);

        // Only a newcomer is checked. A row already on the drawer passed this when it was added, and
        // keeping it hands nobody anything — while checking it again would refuse every save of a
        // drawer whose assignee has since left, because the soft-delete filter hides them: the admin
        // could not so much as rename it. The leaver stays until someone unticks them.
        var newcomers = requested.Except(existing.Select(vu => vu.UserId)).ToList();

        // Matched by hand as well as by the global filter, which ApplicationUser does carry but which
        // turns into a bypass for a session with no tenant. A well-formed id from another shop that
        // slipped through would get a drawer they can read, write and empty.
        var valid = await context
            .Users.Where(u => newcomers.Contains(u.Id) && u.TenantId == tenantId)
            .Select(u => u.Id)
            .ToListAsync(cancellationToken);

        if (valid.Count != newcomers.Count)
            return Result.Failure(UserErrors.NotFound(newcomers.Except(valid).First()));

        var removed = existing.Where(vu => !requested.Contains(vu.UserId)).ToList();
        if (removed.Count > 0)
            context.VaultUsers.RemoveRange(removed);

        var added = valid
            .Select(userId => new VaultUser
            {
                VaultId = vaultId,
                UserId = userId,
                AssignedAt = timeProvider.GetUtcNow(),
            })
            .ToList();

        if (added.Count > 0)
            context.VaultUsers.AddRange(added);

        return Result.Success();
    }
}
