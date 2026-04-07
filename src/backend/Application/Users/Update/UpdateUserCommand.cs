using KuyumSmart.Application.Common.Extensions;
using KuyumSmart.Application.Common.Interfaces;
using KuyumSmart.Application.Common.Interfaces.Authentication;
using KuyumSmart.Application.Common.Interfaces.Messaging;
using KuyumSmart.Domain.Common;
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
    string Role
) : ICommand;

public sealed class UpdateUserCommandHandler(IUserManager userManager) : ICommandHandler<UpdateUserCommand>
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

        // Update basic info using already-loaded user (avoids 2nd lookup)
        var updateResult = await userManager.UpdateUserProfileAsync(
            user,
            request.FirstName,
            request.LastName,
            request.PhoneNumber,
            request.Email
        );

        if (updateResult.IsFailure)
            return Result.Failure(updateResult.Error);

        var roleResult = await userManager.UpdateUserRoleAsync(user, request.Role);

        if (roleResult.IsFailure)
            return Result.Failure(roleResult.Error);

        return Result.Success();
    }
}
