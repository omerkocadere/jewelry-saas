using KuyumSmart.Application.Common.UserNames;

namespace KuyumSmart.Application.Users.Search;

/// <param name="IsDeleted">
/// The account has been soft-deleted. Still offered, because the products this person entered are
/// still there and have to stay filterable — the client marks the option rather than hiding it.
/// </param>
public record UserSearchDto(int Id, string FullName, bool IsDeleted);

/// <summary>
/// Returns up to 20 users matching the search term: every shop's for the platform, the shop's own for a shop.
/// Used by the SuperAdmin's "filter by seller" autocomplete, the only caller (the endpoint is SuperAdmin-only).
/// </summary>
/// <remarks>
/// <para>
/// <b>Whose users.</b> A shop's request reads its own shop's accounts through the tenant filter. The platform's reads
/// every shop's, and says so with <c>AcrossShops()</c>: its own filter would show it the platform accounts alone.
/// </para>
/// <para>
/// <b>Why no caching (unlike <see cref="SearchTenantsQuery"/>):</b>
/// Caching is appropriate for <c>SearchTenantsQuery</c> because the tenant list is small,
/// global, and rarely changes. User lists are per-tenant, can be large, and change frequently
/// (staff added/removed). Caching would require a <c>Users</c> cache tag and
/// <c>ICacheInvalidating</c> on every user mutation command — complexity not justified for an
/// autocomplete that already limits results to <see cref="MaxResults"/> via a fast DB query.
/// </para>
/// </remarks>
public record SearchUsersQuery(string? Term = null) : IQuery<List<UserSearchDto>>, ITenantScoped, IOpenToSuperAdmin;

internal sealed class SearchUsersQueryHandler(IApplicationDbContext dbContext)
    : IQueryHandler<SearchUsersQuery, List<UserSearchDto>>
{
    private const int MaxResults = 20;

    public async Task<Result<List<UserSearchDto>>> Handle(SearchUsersQuery request, CancellationToken cancellationToken)
    {
        var term = request.Term?.Trim();
        var hasTerm = !string.IsNullOrWhiteSpace(term);

        var accounts = dbContext.DataScope.IsPlatform ? dbContext.Users.AcrossShops() : dbContext.Users;
        var query = accounts
            .WithDeleted()
            .WhereIf(hasTerm, u => u.FirstName.Contains(term!) || u.LastName.Contains(term!))
            // Deleted last, and not for looks: Take(MaxResults) over an unordered mix would let
            // leavers crowd live staff out of the suggestions, which is the opposite of the point.
            .OrderBy(u => u.IsDeleted)
            .ThenBy(u => u.FirstName)
            .ThenBy(u => u.LastName)
            .Take(MaxResults)
            // The shared display-name rule, not an inline concatenation: an account with no first or
            // last name on file falls back to the login, so this picker names the same person the
            // product tables and scan reports name, instead of offering a blank row.
            .Select(UserNameExtensions.ToUserRef);

        var results = await query.ToListAsync(cancellationToken);

        return Result.Success(results.ConvertAll(u => new UserSearchDto(u.Id, u.DisplayName, u.IsDeleted)));
    }
}
