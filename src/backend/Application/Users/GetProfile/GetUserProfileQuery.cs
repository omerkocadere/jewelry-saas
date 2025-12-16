using KuyumSmart.Application.Users.Common;
using KuyumSmart.Domain.Users;

namespace KuyumSmart.Application.Users.GetProfile;

/// <summary>
/// Query to get the current user's profile information.
/// Requires authenticated user context.
/// </summary>
public sealed record GetUserProfileQuery : IQuery<UserProfileDto>;

public sealed class GetUserProfileQueryHandler(ICurrentUser currentUser)
    : IQueryHandler<GetUserProfileQuery, UserProfileDto>
{
    public Task<Result<UserProfileDto>> Handle(GetUserProfileQuery request, CancellationToken cancellationToken)
    {
        // Check if user is authenticated
        if (!currentUser.IsAuthenticated || currentUser.UserId is null)
        {
            return Task.FromResult(Result.Failure<UserProfileDto>(UserErrors.InvalidToken));
        }

        var profile = new UserProfileDto
        {
            Id = currentUser.UserId.Value,
            Email = currentUser.Email ?? string.Empty,
            FirstName = currentUser.FirstName ?? string.Empty,
            LastName = currentUser.LastName ?? string.Empty,
            FullName = $"{currentUser.FirstName} {currentUser.LastName}".Trim(),
            TenantName = currentUser.TenantName ?? string.Empty,
            IsEmailConfirmed = true,
            Roles = [.. currentUser.Roles],
            LastLoginAt = null,
        };

        return Task.FromResult(Result.Success(profile));
    }
}
