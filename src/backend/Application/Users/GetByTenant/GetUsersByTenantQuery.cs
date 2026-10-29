using KuyumSmart.Application.Common.UserNames;
using KuyumSmart.Application.Users.Common;
using KuyumSmart.Domain.Tenants;
using KuyumSmart.Domain.Users;

namespace KuyumSmart.Application.Users.GetByTenant;

/// <param name="IncludeDeleted">
/// Include soft-deleted accounts, flagged with <see cref="UserProfileDto.IsDeleted"/>. True for the
/// "filter by user" pickers, which must still be able to name a leaver who created half the
/// catalogue; false for the user-management grid, whose every row offers Edit and Reset password.
/// </param>
public sealed record GetUsersByTenantQuery(int TenantId, bool IncludeDeleted = false)
    : IQuery<List<UserProfileDto>>,
        ITenantScoped,
        IOpenToSuperAdmin;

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
        int tenantId;
        IQueryable<IUser> accounts;

        if (currentUser.IsSuperAdmin)
        {
            tenantId = request.TenantId;

            // Validate tenant exists before querying users
            var tenantExists = await dbContext.Tenants.AnyAsync(t => t.Id == tenantId, cancellationToken);

            if (!tenantExists)
                return Result.Failure<List<UserProfileDto>>(TenantErrors.NotFound);

            // The platform reads the shop it names: across shops, narrowed to that one.
            accounts = dbContext.Users.AcrossShops();
        }
        else if (currentUser.IsTenantAdmin || currentUser.IsStockOfficer)
        {
            // Non-SuperAdmin roles can only see users within their own tenant
            tenantId = currentUser.TenantId!.Value;
            accounts = dbContext.Users;
        }
        else
        {
            return Result.Failure<List<UserProfileDto>>(UserErrors.Forbidden);
        }

        // Get users for tenant
        if (request.IncludeDeleted)
            accounts = accounts.WithDeleted();
        var users = await accounts.Where(u => u.TenantId == tenantId).ToListAsync(cancellationToken);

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
                    // The shared rule, so an account with no name on file falls back to its login
                    // rather than reaching the "filter by user" pickers as a blank option.
                    FullName = UserNameExtensions.Format(user.FirstName, user.LastName, user.UserName, user.Email),
                    PhoneNumber = user.PhoneNumber,
                    Roles = [.. roles],
                    StoreId = user.StoreId,
                    IsDeleted = user.IsDeleted,
                };
            })
            .ToList();

        return Result.Success(userDtos);
    }
}
