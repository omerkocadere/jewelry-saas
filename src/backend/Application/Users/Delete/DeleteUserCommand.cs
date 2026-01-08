using KuyumSmart.Domain.Users;

namespace KuyumSmart.Application.Users.Delete;

/// <summary>
/// Delete user (with last admin protection)
/// </summary>
public sealed record DeleteUserCommand(string UserId) : ICommand;

public sealed class DeleteUserCommandHandler(
    IUserManager userManager,
    ICurrentUser currentUser,
    IApplicationDbContext dbContext
) : ICommandHandler<DeleteUserCommand>
{
    public async Task<Result> Handle(DeleteUserCommand request, CancellationToken cancellationToken)
    {
        // Parse UserId
        if (!int.TryParse(request.UserId, out var userId))
            return Result.Failure(UserErrors.NotFound);

        // Get target user
        var user = await userManager.FindByIdAsync(userId);

        if (user is null)
            return Result.Failure(UserErrors.NotFound);

        // Authorization: SuperAdmin can delete any user, Admin only own tenant's users
        if (!currentUser.IsSuperAdmin && (!currentUser.IsTenantAdmin || user.TenantId != currentUser.TenantId))
            return Result.Failure(UserErrors.Unauthorized);

        // Last admin protection - Get all tenant users and their roles in batch (avoids N+1)
        var tenantUsers = await dbContext.Users.ToListAsync(cancellationToken);

        var tenantUserIds = tenantUsers.Select(u => u.Id).ToList();
        var userRolesMap = await userManager.GetRolesForUsersBatchAsync(tenantUserIds);

        // Check if user to delete is an admin
        var userRoles = userRolesMap.GetValueOrDefault(userId, []);

        if (userRoles.Contains(Roles.TenantAdmin))
        {
            // Count admins in tenant using batch-fetched roles
            var tenantAdminCount = userRolesMap.Values.Count(roles => roles.Contains(Roles.TenantAdmin));

            if (tenantAdminCount <= 1)
                return Result.Failure(UserErrors.CannotDeleteLastAdmin);
        }

        // Delete user using UserManager service method (already-loaded user)
        var deleteResult = await userManager.DeleteUserAsync(user);

        return deleteResult;
    }
}
