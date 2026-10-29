using System.Linq.Expressions;

namespace KuyumSmart.Application.Common.UserNames;

/// <summary>One user, as far as anything outside Identity needs to care.</summary>
/// <param name="IsDeleted">
/// The account has been soft-deleted. The name is still reported — the client marks it rather than
/// dropping it, because a table that forgets who entered the stock is worse than one that says the
/// person has left.
/// </param>
internal sealed record UserRef(int Id, string DisplayName, bool IsDeleted);

internal static class UserNameExtensions
{
    /// <summary>
    /// The display-name rule, once: full name, else the login, else the e-mail.
    /// </summary>
    /// <remarks>
    /// An expression field rather than a method: EF must see the tree to translate it, and a method
    /// call would not translate. This previously existed as four inline copies (the participant
    /// mapping config, the scan report twice, the scan product list) under a comment pointing at a
    /// <c>ToDisplayName</c> that no longer existed, plus a fifth in-memory copy in
    /// <c>RegisterQrScanItemCommand</c>.
    /// </remarks>
    internal static readonly Expression<Func<IUser, UserRef>> ToUserRef = u => new UserRef(
        u.Id,
        (u.FirstName + " " + u.LastName).Trim() != ""
            ? (u.FirstName + " " + u.LastName).Trim()
            : u.UserName ?? u.Email ?? "",
        u.IsDeleted
    );

    /// <summary>The same rule for values already in memory — claims rather than rows.</summary>
    internal static string Format(string? first, string? last, string? userName = null, string? email = null)
    {
        var full = $"{first} {last}".Trim();
        return full.Length > 0 ? full : userName ?? email ?? string.Empty;
    }

    /// <summary>
    /// Resolves display names for a set of nullable user IDs in one standalone query.
    /// Returns an empty lookup when the input set is empty.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b><c>WithDeleted()</c> lives here and nowhere else.</b> <c>IgnoreQueryFilters</c> is a
    /// query-level flag, not a per-subquery one, so lifting the soft-delete filter at a call site
    /// would also lift it off the soft-deletable <c>Product</c> or <c>TransferRequest</c> that call
    /// site is paging — leaking trashed rows to fix a missing name. Hence the two-step shape: page
    /// first, then resolve names against <c>Users</c> alone.
    /// </para>
    /// <para>
    /// <b>Among the people the scope reads</b> (<see cref="Among"/>): a shop's own, leavers included —
    /// soft delete does not clear <c>TenantId</c>, so a shop sees its own leavers and nobody else's —
    /// and every shop's in the platform scope, whose screens list every shop's rows and name the
    /// people on them.
    /// </para>
    /// </remarks>
    internal static async Task<UserNameLookup> ResolveAsync(
        this IQueryable<IUser> users,
        IEnumerable<int?> userIds,
        CancellationToken cancellationToken = default
    )
    {
        var ids = Distinct(userIds);

        if (ids.Count == 0)
            return UserNameLookup.Empty;

        var rows = await Among(users)
            .WithDeleted()
            .Where(u => ids.Contains(u.Id))
            .Select(ToUserRef)
            .ToListAsync(cancellationToken);

        return new UserNameLookup(rows.ToDictionary(r => r.Id));
    }

    /// <summary>
    /// Which of these IDs belong to deleted accounts, without their current names.
    /// </summary>
    /// <remarks>
    /// <para>The sales report needs exactly this and not <see cref="ResolveAsync"/>: its seller label is
    /// the fiş's <c>SellerFullName</c>, a snapshot taken at sale time, and overwriting it with the
    /// account's present name would rewrite history.</para>
    ///
    /// <para>Asked among the same people as <see cref="ResolveAsync"/> (<see cref="Among"/>).</para>
    /// </remarks>
    internal static async Task<HashSet<int>> DeletedIdsAsync(
        this IQueryable<IUser> users,
        IEnumerable<int?> userIds,
        CancellationToken cancellationToken = default
    )
    {
        var ids = Distinct(userIds);

        if (ids.Count == 0)
            return [];

        var deleted = await Among(users)
            .WithDeleted()
            .Where(u => ids.Contains(u.Id) && u.IsDeleted)
            .Select(u => u.Id)
            .ToListAsync(cancellationToken);

        return [.. deleted];
    }

    /// <summary>
    /// The people a name is looked up among: every shop's in the platform scope, the shop's own otherwise.
    /// </summary>
    /// <remarks>
    /// The ids come off rows the caller already read, so the lookup never reaches wider than those rows did: a shop's
    /// rows name its own people, and the platform's name every shop's.
    /// </remarks>
    private static IQueryable<IUser> Among(IQueryable<IUser> users) => users.InPlatform() ? users.AcrossShops() : users;

    private static List<int> Distinct(IEnumerable<int?> userIds) =>
        [.. userIds.Where(id => id.HasValue).Select(id => id!.Value).Distinct()];
}

/// <summary>
/// Resolved user names, keyed by ID. Built by <see cref="UserNameExtensions.ResolveAsync"/>.
/// </summary>
internal sealed class UserNameLookup(Dictionary<int, UserRef> rows)
{
    public static UserNameLookup Empty { get; } = new([]);

    public UserRef? Find(int? id) => id.HasValue && rows.TryGetValue(id.Value, out var row) ? row : null;

    /// <summary>
    /// Name and deleted flag for one id, as a <see cref="UserDisplay"/> — off a single lookup, for a
    /// call site that wants both. Empty name when unresolved (unknown id, hard-deleted account, or
    /// another tenant) — never null, so a caller with nothing to show renders a plain dash rather
    /// than special-casing absence.
    /// </summary>
    public UserDisplay Get(int? id)
    {
        var row = Find(id);
        return new UserDisplay(row?.DisplayName ?? string.Empty, row?.IsDeleted ?? false);
    }

    /// <summary>
    /// Same pair as <see cref="Get"/>, but null instead of an empty name when the id doesn't
    /// resolve — for a DTO field that is nullable today: no id at all (nothing to show), or an id
    /// from a hard-deleted account or another tenant.
    /// </summary>
    public UserDisplay? GetOrNull(int? id)
    {
        var row = Find(id);
        return row is null ? null : new UserDisplay(row.DisplayName, row.IsDeleted);
    }

    /// <summary>
    /// Fills <see cref="IAuditUserNames"/> name and deleted-flag pairs on each item, plus the seller
    /// flag on any item that also implements <see cref="ISellerUserName"/>. Items whose user could
    /// not be resolved are left exactly as they arrived: name null, flag false.
    /// </summary>
    public void Enrich<T>(IEnumerable<T> items)
        where T : IAuditUserNames
    {
        foreach (var dto in items)
        {
            if (Find(dto.CreatedBy) is { } created)
                (dto.CreatedByFullName, dto.CreatedByIsDeleted) = (created.DisplayName, created.IsDeleted);

            if (Find(dto.LastModifiedBy) is { } modified)
                (dto.LastModifiedByFullName, dto.LastModifiedByIsDeleted) = (modified.DisplayName, modified.IsDeleted);

            // A runtime test rather than a second generic constraint: the product DTOs carry a seller
            // and the other audited DTOs do not, and one call that fills whatever the DTO declares is
            // what stops the next product handler from resolving the names and forgetting the flag.
            // The name is never touched — see ISellerUserName.
            if (dto is ISellerUserName seller)
                seller.SoldByUserIsDeleted = Find(seller.SoldByUserId)?.IsDeleted ?? false;
        }
    }
}
