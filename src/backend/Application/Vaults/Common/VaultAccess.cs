using KuyumSmart.Domain.Vaults;

namespace KuyumSmart.Application.Vaults.Common;

/// <summary>
/// The single writer for "may this user touch this drawer?".
/// </summary>
/// <remarks>
/// <para><b>This is the whole authorization rule for vaults, and it lives nowhere else.</b> It cannot
/// be a policy or a claim: a user belongs to one store at most and <c>store_id</c> carries that single
/// value, but two or three sellers share one drawer and one seller works several — the relationship is
/// many-to-many and only <see cref="VaultUser"/> knows it. The tenant filter does not narrow to a
/// store and narrows to a drawer even less, so a handler that forgets to ask gives every seller in the
/// tenant the run of every drawer, and nothing in the response says so.</para>
///
/// <para>One copy for the same reason <c>CustomerTagAssignment.ApplyAsync</c> is one copy: a second
/// would be the one that forgot a case.</para>
/// </remarks>
internal static class VaultAccess
{
    /// <summary>
    /// Narrows a vault query to the drawers this user may work.
    /// </summary>
    /// <remarks>
    /// An admin reaches every drawer in the tenant — they are who assigns the rest, and a manager
    /// locked out of a drawer cannot fix a miscount in it. Everyone else sees only their assignments.
    /// </remarks>
    public static IQueryable<Vault> Accessible(this IQueryable<Vault> vaults, ICurrentUser user) =>
        user.IsAnyAdmin ? vaults : vaults.Where(v => v.AssignedUsers.Any(u => u.UserId == user.UserId));

    /// <summary>
    /// Says whether this user may <b>read</b> <paramref name="vaultId"/>, or why not.
    /// </summary>
    /// <remarks>
    /// <para>The read counterpart of <see cref="FindWritableAsync"/>, and it stops one step short of
    /// it: <b>a closed drawer is readable</b>, because its history is why it was closed rather than
    /// deleted.</para>
    ///
    /// <para>Not-found and not-assigned stay distinct for the same reason they do there — "no such
    /// vault" sends a seller looking for a bug instead of to their manager. The existence check only
    /// runs on the failing path, so the ordinary case is one query.</para>
    /// </remarks>
    public static async Task<Result> EnsureReadableAsync(
        IApplicationDbContext context,
        ICurrentUser user,
        int vaultId,
        CancellationToken cancellationToken
    )
    {
        var reachable = await context
            .Vaults.AsNoTracking()
            .Accessible(user)
            .AnyAsync(v => v.Id == vaultId, cancellationToken);

        if (reachable)
            return Result.Success();

        var exists = await context.Vaults.AsNoTracking().AnyAsync(v => v.Id == vaultId, cancellationToken);

        return Result.Failure(exists ? VaultErrors.NotAssigned : VaultErrors.NotFound(vaultId));
    }

    /// <summary>
    /// Loads a drawer this user may record movements against, or says why not.
    /// </summary>
    /// <remarks>
    /// The three answers are deliberately distinct. Not in the tenant is 404. In the tenant but not
    /// assigned is 403 — the drawer is a real thing the staff name out loud, and answering "no such
    /// vault" sends a seller looking for a bug instead of to their manager. Closed is 409: the drawer
    /// exists, they may see it, it just takes no more movements.
    /// </remarks>
    public static async Task<Result<Vault>> FindWritableAsync(
        IApplicationDbContext context,
        ICurrentUser user,
        int vaultId,
        CancellationToken cancellationToken
    )
    {
        var vault = await context
            .Vaults.Include(v => v.AssignedUsers)
            .FirstOrDefaultAsync(v => v.Id == vaultId, cancellationToken);

        if (vault is null)
            return Result.Failure<Vault>(VaultErrors.NotFound(vaultId));

        if (!user.IsAnyAdmin && !vault.IsAssignedTo(user.UserId))
            return Result.Failure<Vault>(VaultErrors.NotAssigned);

        if (!vault.IsActive)
            return Result.Failure<Vault>(VaultErrors.Inactive);

        return Result.Success(vault);
    }
}
