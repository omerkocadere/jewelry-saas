namespace KuyumSmart.Application.Users.Create;

public sealed record CreateUserCommand(
    string Email,
    string Password,
    string FirstName,
    string LastName,
    string? PhoneNumber,
    string Role
) : ICommand<int>;

public sealed class CreateUserCommandHandler(IUserManager userManager, ICurrentUser currentUser)
    : ICommandHandler<CreateUserCommand, int>
{
    public async Task<Result<int>> Handle(CreateUserCommand request, CancellationToken cancellationToken)
    {
        // Create user using UserManager
        var createResult = await userManager.CreateUserAsync(
            request.Email,
            request.Password,
            request.FirstName,
            request.LastName,
            request.PhoneNumber,
            currentUser.TenantId
        );

        if (createResult.IsFailure)
            return Result.Failure<int>(createResult.Error);

        var userId = createResult.Value;

        // Assign role
        var roleResult = await userManager.AddToRoleAsync(userId, request.Role);

        if (roleResult.IsFailure)
        {
            // Rollback: delete the user if role assignment fails
            await userManager.DeleteUserAsync(userId);
            return Result.Failure<int>(roleResult.Error);
        }

        return userId;
    }
}
