using KuyumSmart.Domain.Users;

namespace KuyumSmart.Application.Users.Update;

/// <summary>
/// Update existing user (not for self-profile update, use UpdateUserProfileCommand for that)
/// </summary>
public sealed record UpdateUserCommand(
    string UserId,
    string FirstName,
    string LastName,
    string? PhoneNumber,
    string Email,
    string Role,
    int? StoreId
) : ICommand;

public sealed class UpdateUserCommandHandler(IUserManager userManager, ICurrentUser currentUser)
    : ICommandHandler<UpdateUserCommand>
{
    public async Task<Result> Handle(UpdateUserCommand request, CancellationToken cancellationToken)
    {
        // Parse UserId
        if (!int.TryParse(request.UserId, out var userId))
            return Result.Failure(UserErrors.NotFound());

        // Get target user ONCE
        var user = await userManager.FindByIdAsync(userId);

        if (user is null)
            return Result.Failure(UserErrors.NotFound(userId));

        // Authorization: SuperAdmin can update any user, TenantAdmin only own tenant's users
        if (!currentUser.IsSuperAdmin && (!currentUser.IsTenantAdmin || user.TenantId != currentUser.TenantId))
            return Result.Failure(UserErrors.Forbidden);

        // Last TenantAdmin protection — check BEFORE committing any changes
        var currentRoles = await userManager.GetRolesAsync(userId);
        if (currentRoles.Contains(Roles.TenantAdmin) && request.Role != Roles.TenantAdmin)
        {
            if (user.TenantId is null)
                return Result.Failure(UserErrors.Forbidden);

            if (await userManager.IsLastTenantAdminAsync(user.TenantId, cancellationToken))
                return Result.Failure(UserErrors.CannotDemoteLastAdmin);
        }

        // Update basic info using already-loaded user (avoids 2nd lookup)
        var profileResult = await userManager.UpdateUserProfileAsync(
            user,
            request.FirstName,
            request.LastName,
            request.PhoneNumber,
            request.Email
        );

        if (profileResult.IsFailure)
            return Result.Failure(profileResult.Error);

        var roleResult = await userManager.UpdateUserRoleAsync(user, request.Role);
        if (roleResult.IsFailure)
            return Result.Failure(roleResult.Error);

        // When promoting to TenantAdmin, clear any store binding.
        // When switching between store-scoped roles, apply the new store.
        var effectiveStoreId = request.Role == Roles.TenantAdmin ? null : request.StoreId;
        return await userManager.SetUserStoreAsync(user, effectiveStoreId);
    }
}
