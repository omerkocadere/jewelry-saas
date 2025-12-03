using KuyumSmart.Domain.Stores;
using KuyumSmart.Domain.Users;

namespace KuyumSmart.Application.Users.Register;

public sealed record RegisterUserCommand(string StoreName, string Email, string Password) : ICommand<int>;

public sealed class RegisterUserCommandHandler(IUserManager userManager, IApplicationDbContext dbContext)
    : ICommandHandler<RegisterUserCommand, int>
{
    private const string DefaultRole = "User";

    public async Task<Result<int>> Handle(RegisterUserCommand request, CancellationToken cancellationToken)
    {
        // Check if email already exists
        var existingUser = await userManager.FindByEmailAsync(request.Email);
        if (existingUser is not null)
        {
            return Result.Failure<int>(UserErrors.EmailAlreadyExists);
        }

        // Create user (email is used as username - Identity API default behavior)
        var createResult = await userManager.CreateUserAsync(
            request.Email,
            request.Password,
            firstName: string.Empty,
            lastName: string.Empty
        );

        if (createResult.IsFailure)
        {
            return Result.Failure<int>(createResult.Error);
        }

        var userId = createResult.Value;

        // Assign default role - required for proper authorization
        var roleResult = await userManager.AddToRoleAsync(userId, DefaultRole);
        if (roleResult.IsFailure)
        {
            // Rollback: delete the user if role assignment fails
            await userManager.DeleteUserAsync(userId);
            return Result.Failure<int>(UserErrors.RoleAssignmentFailed);
        }

        // Create store
        var store = new Store { Name = request.StoreName, UserId = userId };

        dbContext.Stores.Add(store);
        await dbContext.SaveChangesAsync(cancellationToken);

        return userId;
    }
}
