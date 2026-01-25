using KuyumSmart.Domain.Subscriptions;

namespace KuyumSmart.Application.Users.Create;

public sealed record CreateUserCommand(
    string Email,
    string Password,
    string FirstName,
    string LastName,
    string? PhoneNumber,
    string Role
) : ICommand<int>;

public sealed class CreateUserCommandHandler(
    IUserManager userManager,
    ICurrentUser currentUser,
    ISubscriptionLimitService limitService
) : ICommandHandler<CreateUserCommand, int>
{
    public async Task<Result<int>> Handle(CreateUserCommand request, CancellationToken cancellationToken)
    {
        // Check subscription limits before creating user (skip for SuperAdmin)
        if (currentUser.TenantId.HasValue)
        {
            var limitCheck = await limitService.CanAddUserAsync(currentUser.TenantId.Value);

            if (!limitCheck.IsAllowed)
            {
                return Result.Failure<int>(
                    SubscriptionErrors.UserLimitReached(limitCheck.CurrentCount, limitCheck.Limit)
                );
            }
        }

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
