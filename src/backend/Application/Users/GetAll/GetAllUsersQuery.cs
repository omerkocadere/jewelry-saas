using KuyumSmart.Application.Users.Common;
using KuyumSmart.Domain.Users;

namespace KuyumSmart.Application.Users.GetAll;

public record GetAllUsersQuery : QueryParamsBase, IQuery<PaginatedList<UserProfileDto>>
{
    /// <summary>What the list may be sorted by — see <see cref="QueryParamsBase.SortableBy"/>.</summary>
    internal static readonly SortColumns Sorts = SortColumns.Of("firstName", "lastName", "email", "Tenant.Name");

    public override SortColumns SortableBy(ICurrentUser caller) => Sorts;

    public string? FirstName { get; init; }
    public string? LastName { get; init; }
    public string? Email { get; init; }
    public string? TenantName { get; init; }
    public string? Role { get; init; }
}

public sealed class GetAllUsersQueryHandler(
    IUserManager userManager,
    ICurrentUser currentUser,
    IApplicationDbContext dbContext
) : IQueryHandler<GetAllUsersQuery, PaginatedList<UserProfileDto>>
{
    public async Task<Result<PaginatedList<UserProfileDto>>> Handle(
        GetAllUsersQuery request,
        CancellationToken cancellationToken
    )
    {
        if (!currentUser.IsSuperAdmin)
            return Result.Failure<PaginatedList<UserProfileDto>>(UserErrors.Forbidden);

        // Live accounts only, deliberately: this is a management grid where every row offers Edit,
        // Delete and Reset password. The "filter by user" pickers are the surface that needs deleted
        // accounts, and they go through GetUsersByTenantQuery(IncludeDeleted: true). UserProfileDto
        // still carries IsDeleted here — always false — so a "show deleted" toggle costs one WithDeleted().
        // Every tenant's accounts, and the platform's own: the SuperAdmin's request reads across tenants.
        var query = dbContext
            .Users.AcrossTenants()
            .Include(u => u.Tenant)
            .WhereIf(request.FirstName, u => u.FirstName.Contains(request.FirstName!))
            .WhereIf(request.LastName, u => u.LastName.Contains(request.LastName!))
            .WhereIf(request.Email, u => u.NormalizedEmail!.Contains(request.Email!.ToUpperInvariant()))
            .WhereIf(request.TenantName, u => u.Tenant != null && u.Tenant.Name.Contains(request.TenantName!));

        // Role filter: composable subquery avoids IN-clause parameter limit on large datasets
        if (request.Role is not null)
        {
            var roleSubquery = userManager.GetUserIdsByRoleQueryable(request.Role);
            query = query.Where(u => roleSubquery.Contains(u.Id));
        }

        // Paginate + project to DTO at DB level (same pattern as GetUserProfileQuery)
        var pagedUsers = await query
            .OrderBy(request.OrderBy ?? "firstName, lastName", GetAllUsersQuery.Sorts)
            .ProjectToPagedAsync<UserProfileDto>(request, cancellationToken);

        // Enrich: FullName (computed) + Roles (separate Identity table) — in-memory after DB
        var userIds = pagedUsers.Items.Select(u => u.Id).ToList();
        var userRolesMap = userIds.Count > 0 ? await userManager.GetRolesForUsersBatchAsync(userIds) : [];

        var enrichedDtos = pagedUsers
            .Items.Select(u =>
                u with
                {
                    FullName = $"{u.FirstName} {u.LastName}".Trim(),
                    Roles = [.. userRolesMap.GetValueOrDefault(u.Id, [])],
                }
            )
            .ToList();

        return Result.Success(
            new PaginatedList<UserProfileDto>(
                enrichedDtos,
                pagedUsers.TotalCount,
                pagedUsers.PageNumber,
                pagedUsers.PageSize
            )
        );
    }
}
