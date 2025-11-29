using KuyumSmart.Domain.Stores;
using KuyumSmart.Domain.Users;

namespace KuyumSmart.Application.Users.Register;

public sealed record RegisterUserCommand(string StoreName, string UserName, string Email, string Password)
    : ICommand<int>;

public sealed class RegisterUserCommandHandler(IUserManager userManager, IApplicationDbContext dbContext)
    : ICommandHandler<RegisterUserCommand, int>
{
    private const string DefaultRole = "User";

    public async Task<Result<int>> Handle(RegisterUserCommand request, CancellationToken cancellationToken)
    {
        // Check if username already exists
        var existingUserByName = await userManager.FindByUserNameAsync(request.UserName);
        if (existingUserByName is not null)
        {
            return Result.Failure<int>(UserErrors.UsernameAlreadyExists);
        }

        // Check if email already exists
        var existingUserByEmail = await userManager.FindByEmailAsync(request.Email);
        if (existingUserByEmail is not null)
        {
            return Result.Failure<int>(UserErrors.EmailAlreadyExists);
        }

        // Create user
        var createResult = await userManager.CreateUserAsync(
            request.UserName,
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

        // Assign default role (failure is logged in UserManagerService, not blocking)
        await userManager.AddToRoleAsync(userId, DefaultRole);

        // Create store
        var store = new Store { Name = request.StoreName, UserId = userId };

        dbContext.Stores.Add(store);
        await dbContext.SaveChangesAsync(cancellationToken);

        return userId;
    }
}
