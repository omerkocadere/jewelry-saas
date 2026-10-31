using KuyumSmart.Domain.Users;

namespace KuyumSmart.Application.Users.ResetPassword;

/// <summary>
/// An admin sets another account's password, with no current password to give. Never the admin's own: that goes
/// through the password change, which asks for the current one.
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
            return Result.Failure(UserErrors.Forbidden);

        // A self-reset asks for no current password, so a session that is not its owner's would take the account.
        if (user.Id == currentUser.UserId)
            return Result.Failure(UserErrors.ResetOwnPassword);

        // Reset password using UserManager (already-loaded user)
        return await userManager.AdminResetPasswordAsync(user, request.NewPassword);
    }
}
