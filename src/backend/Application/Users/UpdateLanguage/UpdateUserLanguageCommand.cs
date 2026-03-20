using KuyumSmart.Domain.Users;

namespace KuyumSmart.Application.Users.UpdateLanguage;

/// <summary>
/// Command to update only the authenticated user's preferred display language.
/// Avoids requiring full profile data (FirstName, LastName, etc.) for a language-only change.
/// </summary>
public record UpdateUserLanguageCommand(string Language) : ICommand;

/// <summary>
/// Loads the current user, preserves all existing profile fields, and updates only the language.
/// </summary>
public class UpdateUserLanguageCommandHandler(IUserManager userManager, ICurrentUser currentUser)
    : ICommandHandler<UpdateUserLanguageCommand>
{
    public async Task<Result> Handle(UpdateUserLanguageCommand request, CancellationToken cancellationToken)
    {
        var user = await userManager.FindByIdAsync(currentUser.UserId!.Value);
        if (user is null)
            return Result.Failure(UserErrors.NotFound);

        var result = await userManager.UpdateUserProfileAsync(
            user,
            user.FirstName,
            user.LastName,
            user.PhoneNumber,
            user.Email ?? string.Empty,
            request.Language
        );

        return result.IsSuccess ? Result.Success() : Result.Failure(result.Error);
    }
}
