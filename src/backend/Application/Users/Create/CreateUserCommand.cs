using KuyumSmart.Domain.Subscriptions;

namespace KuyumSmart.Application.Users.Create;

public sealed record CreateUserCommand(
    string Email,
    string Password,
    string FirstName,
    string LastName,
    string? PhoneNumber,
    string Role,
    int? StoreId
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
                    SubscriptionErrors.SeatLimitReached(limitCheck.CurrentCount, limitCheck.Limit ?? 0)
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
            currentUser.TenantId,
            storeId: request.StoreId
        );

        if (createResult.IsFailure)
            return Result.Failure<int>(createResult.Error);

        var user = createResult.Value;

        // Assign role
        var roleResult = await userManager.AddToRoleAsync(user, request.Role);

        if (roleResult.IsFailure)
        {
            // Rollback: delete the user if role assignment fails
            await userManager.DeleteUserAsync(user);
            return Result.Failure<int>(roleResult.Error);
        }

        return user.Id;
    }
}
