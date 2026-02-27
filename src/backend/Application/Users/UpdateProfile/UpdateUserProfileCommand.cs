namespace KuyumSmart.Application.Users.UpdateProfile;

/// <summary>
/// Command to update authenticated user's profile information.
/// </summary>
public record UpdateUserProfileCommand(
    string FirstName,
    string LastName,
    string? PhoneNumber,
    string Email,
    string? PreferredLanguage
) : ICommand;

/// <summary>
/// Handler for UpdateUserProfileCommand.
/// Updates user profile and invalidates tokens if email changed.
/// </summary>
public class UpdateUserProfileCommandHandler(IUserManager userManager, ICurrentUser currentUser)
    : ICommandHandler<UpdateUserProfileCommand>
{
    public async Task<Result> Handle(UpdateUserProfileCommand request, CancellationToken cancellationToken)
    {
        var result = await userManager.UpdateUserProfileAsync(
            currentUser.UserId!.Value,
            request.FirstName,
            request.LastName,
            request.PhoneNumber,
            request.Email,
            request.PreferredLanguage
        );

        return result.IsSuccess ? Result.Success() : Result.Failure(result.Error);
    }
}
