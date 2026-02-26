using KuyumSmart.Domain.Users;

namespace KuyumSmart.Application.Admin.Impersonate;

/// <summary>
/// Exits an active impersonation session and restores the original SuperAdmin session.
/// Reads the impersonator_id claim from the current (impersonated) cookie and signs in
/// as the SuperAdmin. Authorization is claim-based, not role-based, because during
/// impersonation the current user does not have the SuperAdmin role.
/// </summary>
public record ExitImpersonationCommand : ICommand;

public sealed class ExitImpersonationCommandHandler(ICurrentUser currentUser, IUserManager userManager)
    : ICommandHandler<ExitImpersonationCommand>
{
    public async Task<Result> Handle(ExitImpersonationCommand request, CancellationToken cancellationToken)
    {
        if (currentUser.ImpersonatorId is not { } impersonatorId)
            return Result.Failure(ImpersonationErrors.NotImpersonating);

        // Restore SuperAdmin's original persistent session
        return await userManager.SignInWithIdAsync(impersonatorId, isPersistent: true, cancellationToken);
    }
}
