using KuyumSmart.Application.Users.Common;
using KuyumSmart.Domain.Users;

namespace KuyumSmart.Application.Users.GetAll;

public record GetAllUsersQuery : QueryParamsBase, IQuery<PaginatedList<UserProfileDto>>
{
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

        var query = dbContext
            .Users.Include(u => u.Tenant)
            .WhereIf(request.FirstName, u => u.FirstName.Contains(request.FirstName!))
            .WhereIf(request.LastName, u => u.LastName.Contains(request.LastName!))
            .WhereIf(request.Email, u => u.Email != null && u.Email.Contains(request.Email!))
            .WhereIf(request.TenantName, u => u.Tenant != null && u.Tenant.Name.Contains(request.TenantName!));

        // Role filter: resolve matching user IDs via identity tables (Infrastructure abstraction)
        if (request.Role is not null)
        {
            var roleUserIds = await userManager.GetUserIdsByRoleAsync(request.Role, cancellationToken);
            query = query.Where(u => roleUserIds.Contains(u.Id));
        }

        // Paginate + project to DTO at DB level (same pattern as GetUserProfileQuery)
        var pagedUsers = await query
            .OrderBy(request.OrderBy ?? "LastName, FirstName")
            .ProjectToPagedAsync<UserProfileDto>(request);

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
