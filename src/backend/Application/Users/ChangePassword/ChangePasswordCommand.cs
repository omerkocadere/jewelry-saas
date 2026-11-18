using KuyumSmart.Domain.Users;

namespace KuyumSmart.Application.Users.ChangePassword;

/// <summary>The signed-in account's new password, and its current one to prove it is theirs.</summary>
public sealed record ChangePasswordCommand(string CurrentPassword, string NewPassword) : ICommand;

/// <summary>
/// Changes the signed-in account's own password. Every session of the account, this one included, ends at its next
/// security-stamp check.
/// </summary>
/// <remarks>
/// Not tenant-scoped: every account has a password, a SuperAdmin's too. The account is read in the request's own data
/// scope, where it lives — its tenant's, or the platform's for a SuperAdmin.
/// </remarks>
public sealed class ChangePasswordCommandHandler(ICurrentUser currentUser, IUserManager userManager, ILocalizer localizer)
    : ICommandHandler<ChangePasswordCommand>
{
    public async Task<Result> Handle(ChangePasswordCommand request, CancellationToken cancellationToken)
    {
        if (currentUser.UserId is not { } userId)
            return Result.Failure(UserErrors.Unauthorized);

        // The password is the user's own secret, and the change would be recorded as theirs. Support resets it from the
        // user list instead.
        if (currentUser.ImpersonatorId is not null)
            return Result.Failure(UserErrors.ImpersonatedPasswordChange);

        var user = await userManager.FindByIdAsync(userId);
        if (user is null)
            return Result.Failure(UserErrors.NotFound(userId));

        var changed = await userManager.ChangePasswordAsync(user, request.CurrentPassword, request.NewPassword);

        // On the field the user typed it in, and a 400: a 401 would read to the SPA as the session having ended, and
        // sign the user out for a typo.
        if (changed.IsFailure && changed.Error == UserErrors.CurrentPasswordIncorrect)
            return Result.Failure(
                Error.FieldValidation(
                    new Dictionary<string, string[]>
                    {
                        [nameof(ChangePasswordCommand.CurrentPassword)] = [localizer[changed.Error]],
                    }
                )
            );

        return changed;
    }
}
