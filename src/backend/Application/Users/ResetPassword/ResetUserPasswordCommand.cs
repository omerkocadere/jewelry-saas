using KuyumSmart.Domain.Users;

namespace KuyumSmart.Application.Users.ResetPassword;

/// <summary>
/// Reset user password (Admin resets other users, not self password change)
/// </summary>
public sealed record ResetUserPasswordCommand(string UserId, string NewPassword) : ICommand;

public sealed class ResetUserPasswordCommandHandler(IUserManager userManager, ICurrentUser currentUser)
    : ICommandHandler<ResetUserPasswordCommand>
{
    public async Task<Result> Handle(ResetUserPasswordCommand request, CancellationToken cancellationToken)
    {
        // Parse UserId
        if (!int.TryParse(request.UserId, out var userId))
            return Result.Failure(UserErrors.NotFound());

        // Get target user ONCE
        var user = await userManager.FindByIdAsync(userId);

        if (user is null)
            return Result.Failure(UserErrors.NotFound(userId));

        // Authorization: SuperAdmin can reset any user, Admin only own tenant's users
        if (!currentUser.IsSuperAdmin && (!currentUser.IsTenantAdmin || user.TenantId != currentUser.TenantId))
            return Result.Failure(UserErrors.Unauthorized);

        // Reset password using UserManager (already-loaded user)
        return await userManager.AdminResetPasswordAsync(user, request.NewPassword);
    }
}
