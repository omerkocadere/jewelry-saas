using KuyumSmart.Domain.Users;

namespace KuyumSmart.Application.Users.CreateSuperAdmin;

public sealed record CreateSuperAdminCommand(string Email, string Password, string FirstName, string LastName)
    : ICommand<int>;

public sealed class CreateSuperAdminCommandHandler(IUserManager userManager, ICurrentUser currentUser)
    : ICommandHandler<CreateSuperAdminCommand, int>
{
    public async Task<Result<int>> Handle(CreateSuperAdminCommand request, CancellationToken cancellationToken)
    {
        if (!currentUser.IsSuperAdmin)
            return Result.Failure<int>(UserErrors.Forbidden);

        // Create the user without a tenant (TenantId = null for SuperAdmin)
        var createResult = await userManager.CreateUserAsync(
            request.Email,
            request.Password,
            request.FirstName,
            request.LastName,
            phoneNumber: null,
            tenantId: null
        );

        if (createResult.IsFailure)
            return Result.Failure<int>(createResult.Error);

        var user = createResult.Value;

        var roleResult = await userManager.AddToRoleAsync(user, Roles.SuperAdmin);

        if (roleResult.IsFailure)
        {
            await userManager.DeleteUserAsync(user);
            return Result.Failure<int>(roleResult.Error);
        }

        return user.Id;
    }
}
