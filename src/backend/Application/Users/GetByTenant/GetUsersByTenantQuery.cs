using KuyumSmart.Application.Users.Common;
using KuyumSmart.Domain.Tenants;
using KuyumSmart.Domain.Users;

namespace KuyumSmart.Application.Users.GetByTenant;

public sealed record GetUsersByTenantQuery(int TenantId) : IQuery<List<UserProfileDto>>;

public sealed class GetUsersByTenantQueryHandler(
    IUserManager userManager,
    ICurrentUser currentUser,
    IApplicationDbContext dbContext
) : IQueryHandler<GetUsersByTenantQuery, List<UserProfileDto>>
{
    public async Task<Result<List<UserProfileDto>>> Handle(
        GetUsersByTenantQuery request,
        CancellationToken cancellationToken
    )
    {
        int tenantId = 0;

        if (currentUser.IsSuperAdmin)
        {
            tenantId = request.TenantId;

            // Validate tenant exists before querying users
            var tenantExists = await dbContext.Tenants.AnyAsync(t => t.Id == tenantId, cancellationToken);

            if (!tenantExists)
                return Result.Failure<List<UserProfileDto>>(TenantErrors.NotFound);
        }
        else if (currentUser.IsTenantAdmin || currentUser.IsStockOfficer)
        {
            // Non-SuperAdmin roles can only see users within their own tenant
            tenantId = currentUser.TenantId!.Value;
        }
        else
        {
            return Result.Failure<List<UserProfileDto>>(UserErrors.Forbidden);
        }

        // Get users for tenant
        var users = await dbContext.Users.Where(u => u.TenantId == tenantId).ToListAsync(cancellationToken);

        // Get roles for all users in single batch query (avoids N+1 problem)
        var userIds = users.Select(u => u.Id).ToList();
        var userRolesMap = await userManager.GetRolesForUsersBatchAsync(userIds);

        // Map to DTOs
        var userDtos = users
            .Select(user =>
            {
                var roles = userRolesMap.GetValueOrDefault(user.Id, []);

                return new UserProfileDto
                {
                    Id = user.Id,
                    Email = user.Email!,
                    FirstName = user.FirstName,
                    LastName = user.LastName,
                    FullName = $"{user.FirstName} {user.LastName}".Trim(),
                    PhoneNumber = user.PhoneNumber,
                    Roles = [.. roles],
                    StoreId = user.StoreId,
                };
            })
            .ToList();

        return Result.Success(userDtos);
    }
}
