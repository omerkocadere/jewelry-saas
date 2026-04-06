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
            return Result.Failure(UserErrors.NotFound());

        // Self-delete protection
        if (userId == currentUser.UserId)
            return Result.Failure(UserErrors.CannotDeleteSelf);

        // Get target user
        var user = await userManager.FindByIdAsync(userId);

        if (user is null)
            return Result.Failure(UserErrors.NotFound(userId));

        // Authorization: SuperAdmin can delete any user, Admin only own tenant's users
        if (!currentUser.IsSuperAdmin && (!currentUser.IsTenantAdmin || user.TenantId != currentUser.TenantId))
            return Result.Failure(UserErrors.Unauthorized);

        // Get target user's roles
        var targetRoles = await userManager.GetRolesAsync(userId);

        // SuperAdmin protection — a SuperAdmin can delete another SuperAdmin, but not the last one
        if (targetRoles.Contains(Roles.SuperAdmin))
        {
            var superAdminSubquery = userManager.GetUserIdsByRoleQueryable(Roles.SuperAdmin);
            var superAdminCount = await dbContext.Users.CountAsync(
                u => superAdminSubquery.Contains(u.Id),
                cancellationToken
            );
            if (superAdminCount <= 1)
                return Result.Failure(UserErrors.CannotDeleteLastSuperAdmin);
        }

        // Last TenantAdmin protection — scoped to target user's tenant only
        if (targetRoles.Contains(Roles.TenantAdmin))
        {
            // Composable subquery avoids IN-clause parameter limit on large platforms
            var tenantAdminSubquery = userManager.GetUserIdsByRoleQueryable(Roles.TenantAdmin);
            var tenantAdminCount = await dbContext.Users.CountAsync(
                u => u.TenantId == user.TenantId && tenantAdminSubquery.Contains(u.Id),
                cancellationToken
            );

            if (tenantAdminCount <= 1)
                return Result.Failure(UserErrors.CannotDeleteLastAdmin);
        }

        // Delete user using UserManager service method (already-loaded user)
        var deleteResult = await userManager.DeleteUserAsync(user);

        return deleteResult;
    }
}
