using KuyumSmart.Application.Users.Common;
using KuyumSmart.Domain.Users;

namespace KuyumSmart.Application.Users.GetProfile;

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
            IsEmailConfirmed = true, // TODO: Add to claims if needed
            Roles = currentUser.Roles.ToList(),
            LastLoginAt = null, // TODO: Add to claims if needed
        };

        return Task.FromResult(Result.Success(profile));
    }
}
