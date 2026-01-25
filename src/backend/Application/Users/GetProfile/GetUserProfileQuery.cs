using KuyumSmart.Application.Users.Common;
using KuyumSmart.Domain.Users;

namespace KuyumSmart.Application.Users.GetProfile;

public sealed record GetUserProfileQuery : IQuery<UserProfileDto>;

public sealed class GetUserProfileQueryHandler(
    ICurrentUser currentUser,
    IApplicationDbContext dbContext,
    IUserManager userManager
) : IQueryHandler<GetUserProfileQuery, UserProfileDto>
{
    public async Task<Result<UserProfileDto>> Handle(GetUserProfileQuery request, CancellationToken cancellationToken)
    {
        var userId = currentUser.UserId!.Value;

        // Fetch user from database to get latest values (not from JWT token)
        var user = await dbContext.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId, cancellationToken);

        if (user is null)
        {
            return Result.Failure<UserProfileDto>(UserErrors.NotFoundWithId(userId));
        }

        // Get roles from UserManager (roles can change without re-login)
        var roles = await userManager.GetRolesAsync(userId);

        var profile = new UserProfileDto
        {
            Id = user.Id,
            Email = user.Email ?? string.Empty,
            FirstName = user.FirstName ?? string.Empty,
            LastName = user.LastName ?? string.Empty,
            FullName = $"{user.FirstName} {user.LastName}".Trim(),
            PhoneNumber = user.PhoneNumber,
            Roles = [.. roles],
            LastLoginAt = user.LastLoginAt,
        };

        return Result.Success(profile);
    }
}
