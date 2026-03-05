using KuyumSmart.Application.Users.Common;
using KuyumSmart.Domain.Users;

namespace KuyumSmart.Application.Users.GetProfile;

public sealed record GetUserProfileQuery : IQuery<UserProfileDto>, ITenantScoped;

public sealed class GetUserProfileQueryHandler(
    ICurrentUser currentUser,
    IApplicationDbContext dbContext,
    IUserManager userManager
) : IQueryHandler<GetUserProfileQuery, UserProfileDto>
{
    public async Task<Result<UserProfileDto>> Handle(GetUserProfileQuery request, CancellationToken cancellationToken)
    {
        var userId = currentUser.UserId!.Value;

        // ProjectToType generates a single LEFT JOIN SQL query via Tenant navigation property.
        // FullName, Roles and IsImpersonating are runtime-only — set via `with` after the query.
        var user = await dbContext
            .Users.AsNoTracking()
            .Where(u => u.Id == userId)
            .ProjectToType<UserProfileDto>()
            .FirstOrDefaultAsync(cancellationToken);

        if (user is null)
        {
            return Result.Failure<UserProfileDto>(UserErrors.NotFoundWithId(userId));
        }

        // Roles come from UserManager — can change without re-login (not in DB projection)
        var roles = await userManager.GetRolesAsync(userId);

        // Load tenant's preferred display currency (SuperAdmin has no tenant → default TRY)
        var preferredCurrency = DisplayCurrency.TRY;
        if (user.TenantId.HasValue)
        {
            preferredCurrency = await dbContext
                .Tenants.AsNoTracking()
                .Where(t => t.Id == user.TenantId.Value)
                .Select(t => t.PreferredCurrency)
                .FirstOrDefaultAsync(cancellationToken);
        }

        return Result.Success(
            user with
            {
                FullName = $"{user.FirstName} {user.LastName}".Trim(),
                Roles = [.. roles],
                IsImpersonating = currentUser.ImpersonatorId is not null,
                PreferredCurrency = preferredCurrency,
            }
        );
    }
}
