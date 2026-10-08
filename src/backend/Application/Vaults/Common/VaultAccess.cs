using KuyumSmart.Domain.Vaults;

namespace KuyumSmart.Application.Vaults.Common;

/// <summary>
/// The single writer for "may this user touch this drawer?".
/// </summary>
/// <remarks>
/// <para><b>This is the whole authorization rule for vaults, and it lives nowhere else.</b> It cannot
/// be a policy or a claim: a user belongs to one store at most and <c>store_id</c> carries that single
/// value, but two or three sellers share one drawer and one seller works several — the relationship is
/// many-to-many and only <see cref="VaultUser"/> knows it, with the store's own kasa as the one drawer
/// the store itself hands to everyone in it (<see cref="Vault.WorkedBy"/>). The tenant filter does not
/// narrow to a store and narrows to a drawer even less, so a handler that forgets to ask gives every
/// seller in the tenant the run of every drawer, and nothing in the response says so.</para>
///
/// <para>One copy for the same reason <c>CounterpartyTagAssignment.ApplyAsync</c> is one copy: a second
/// would be the one that forgot a case.</para>
/// </remarks>
internal static class VaultAccess
{
    /// <summary>
    /// Narrows a vault query to the ones this user may work.
    /// </summary>
    /// <remarks>
    /// <para>An admin reaches every vault in the tenant — they are who assigns the rest, and a manager
    /// locked out of a drawer cannot fix a miscount in it. Everyone else gets <see cref="Vault.WorkedBy"/>:
    /// their assignments, and their own store's kasa.</para>
    ///
    /// <para><b>Composable, and meant to be composed.</b> A read that needs the answer per row — a
    /// picker's flag, who may receive a transfer — captures this query and asks <c>Any</c> of it inside
    /// its own; EF inlines it as a subquery, so the rule still runs once, in one round trip.</para>
    /// </remarks>
    public static IQueryable<Vault> Accessible(this IQueryable<Vault> vaults, ICurrentUser user) =>
        user.IsAnyAdmin ? vaults : vaults.Where(Vault.WorkedBy(user.UserId, user.StoreId));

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
    /// Loads a vault this user may record movements against, or says why not.
    /// </summary>
    /// <remarks>
    /// The three answers are deliberately distinct. Not in the tenant is 404. In the tenant but not
    /// theirs is 403 — the drawer is a real thing the staff name out loud, and answering "no such
    /// vault" sends a seller looking for a bug instead of to their manager. Closed is 409: the drawer
    /// exists, they may see it, it just takes no more movements.
    /// </remarks>
    public static Task<Result<Vault>> FindWritableAsync(
        IApplicationDbContext context,
        ICurrentUser user,
        int vaultId,
        CancellationToken cancellationToken
    ) => FindAsync(context, user, vaultId, accountsByName: false, cancellationToken);

    /// <summary>
    /// Loads where money settling a debt may be posted — a drawer this user works, or any open bank
    /// account — or says why not.
    /// </summary>
    /// <remarks>
    /// <para><b>Assignment gates drawers only.</b> Nobody is "assigned to" Garanti: an account is
    /// reached by being named, the way a card tender on a fiş names the one its money settles into. A
    /// seller who took a havale against a customer's debt is recording where it landed, not opening
    /// the account — they still never see what is in it.</para>
    ///
    /// <para>Whether the account can <i>hold</i> the money is not asked here. That is
    /// <see cref="Vault.Holds"/>, and <c>VaultPosting</c> — the single writer — asks it of every
    /// movement.</para>
    /// </remarks>
    public static Task<Result<Vault>> FindSettlementTargetAsync(
        IApplicationDbContext context,
        ICurrentUser user,
        int vaultId,
        CancellationToken cancellationToken
    ) => FindAsync(context, user, vaultId, accountsByName: true, cancellationToken);

    /// <remarks>
    /// <b>One round trip, tracked.</b> The vault and the answer to "is it theirs" come back together:
    /// the rule is <see cref="Accessible"/>, captured and inlined as a subquery rather than restated
    /// here as a second copy. The vault is tracked because the caller writes through it —
    /// <c>VaultPosting</c> finds it in the change tracker rather than reading it again.
    /// </remarks>
    private static async Task<Result<Vault>> FindAsync(
        IApplicationDbContext context,
        ICurrentUser user,
        int vaultId,
        bool accountsByName,
        CancellationToken cancellationToken
    )
    {
        var workable = context.Vaults.OfAnyKind().Accessible(user);

        var found = await context
            .Vaults.Where(v => v.Id == vaultId)
            .Select(v => new
            {
                Vault = v,
                IsTheirs = (accountsByName && v.Kind == VaultKind.Bank) || workable.Any(w => w.Id == v.Id),
            })
            .FirstOrDefaultAsync(cancellationToken);

        if (found is null)
            return Result.Failure<Vault>(VaultErrors.NotFound(vaultId));

        if (!found.IsTheirs)
            return Result.Failure<Vault>(VaultErrors.NotAssigned);

        if (!found.Vault.IsActive)
            return Result.Failure<Vault>(VaultErrors.Inactive);

        return Result.Success(found.Vault);
    }
}
