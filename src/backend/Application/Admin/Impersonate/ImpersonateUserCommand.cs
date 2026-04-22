using KuyumSmart.Domain.Users;

namespace KuyumSmart.Application.Admin.Impersonate;

/// <summary>
/// Impersonates a target user as SuperAdmin.
/// Validates business rules and delegates cookie setup to IUserAuthService.SignInAsImpersonatedUserAsync.
/// Frontend calls fetchCurrentUserProfile() after this to get updated state — no response body needed.
/// </summary>
public record ImpersonateUserCommand(int UserId) : ICommand;

public sealed class ImpersonateUserCommandHandler(
    ICurrentUser currentUser,
    IUserManager userManager,
    IUserAuthService userAuth
) : ICommandHandler<ImpersonateUserCommand>
{
    public async Task<Result> Handle(ImpersonateUserCommand request, CancellationToken cancellationToken)
    {
        if (!currentUser.IsSuperAdmin)
            return Result.Failure(ImpersonationErrors.NotSuperAdmin);

        var targetUser = await userManager.FindByIdAsync(request.UserId);
        if (targetUser is null)
            return Result.Failure(ImpersonationErrors.UserNotFound);

        var roles = await userManager.GetRolesAsync(targetUser.Id);
        if (roles.Contains(Roles.SuperAdmin))
            return Result.Failure(ImpersonationErrors.CannotImpersonateSuperAdmin);

        if (targetUser.TenantId is null)
            return Result.Failure(ImpersonationErrors.UserHasNoTenant);

        if (currentUser.UserId is not { } adminId)
            return Result.Failure(ImpersonationErrors.NotSuperAdmin);

        return await userAuth.SignInAsImpersonatedUserAsync(targetUser.Id, adminId, cancellationToken);
    }
}
