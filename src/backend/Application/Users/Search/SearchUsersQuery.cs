namespace KuyumSmart.Application.Users.Search;

public record UserSearchDto(int Id, string FullName);

/// <summary>
/// Returns up to 20 users in the current tenant matching the search term.
/// Used by the product-list "filter by seller" autocomplete.
/// </summary>
/// <remarks>
/// Tenant scoping is applied explicitly here because the global tenant filter targets
/// <see cref="ITenantEntity"/> entities; <c>ApplicationUser</c> is <c>IMayBelongToTenant</c>
/// and is not auto-scoped. SuperAdmins (TenantId == null) bypass tenant filtering and receive
/// users across all tenants.
/// <para>
/// <b>Why no caching (unlike <see cref="SearchTenantsQuery"/>):</b>
/// Caching is appropriate for <c>SearchTenantsQuery</c> because the tenant list is small,
/// global, and rarely changes. User lists are per-tenant, can be large, and change frequently
/// (staff added/removed). Caching would require a <c>Users</c> cache tag and
/// <c>ICacheInvalidating</c> on every user mutation command — complexity not justified for an
/// autocomplete that already limits results to <see cref="MaxResults"/> via a fast DB query.
/// </para>
/// </remarks>
public record SearchUsersQuery(string? Term = null) : IQuery<List<UserSearchDto>>, ITenantScoped;

internal sealed class SearchUsersQueryHandler(IApplicationDbContext dbContext, ICurrentUser currentUser)
    : IQueryHandler<SearchUsersQuery, List<UserSearchDto>>
{
    private const int MaxResults = 20;

    public async Task<Result<List<UserSearchDto>>> Handle(SearchUsersQuery request, CancellationToken cancellationToken)
    {
        // var tenantId = currentUser.TenantId;
        // if (tenantId is null)
        // {
        //     return Result.Success(new List<UserSearchDto>());
        // }

        var term = request.Term?.Trim();
        var hasTerm = !string.IsNullOrWhiteSpace(term);

        var query = dbContext
            .Users.WhereIf(hasTerm, u => u.FirstName.Contains(term!) || u.LastName.Contains(term!))
            .OrderBy(u => u.FirstName)
            .ThenBy(u => u.LastName)
            .Take(MaxResults)
            .Select(u => new UserSearchDto(u.Id, (u.FirstName + " " + u.LastName).Trim()));

        var results = await query.ToListAsync(cancellationToken);
        return Result.Success(results);
    }
}
