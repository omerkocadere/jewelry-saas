using KuyumSmart.Application.Users.Common;
using KuyumSmart.Domain.Subscriptions;
using KuyumSmart.Domain.Users;

namespace KuyumSmart.Application.Users.GetProfile;

public sealed record GetUserProfileQuery : IQuery<UserProfileDto>, ITenantScoped, IOpenToSuperAdmin;

public sealed class GetUserProfileQueryHandler(
    ICurrentUser currentUser,
    IApplicationDbContext dbContext,
    IUserManager userManager,
    ISubscriptionStatusService subscriptionStatus
) : IQueryHandler<GetUserProfileQuery, UserProfileDto>
{
    public async Task<Result<UserProfileDto>> Handle(GetUserProfileQuery request, CancellationToken cancellationToken)
    {
        if (currentUser.UserId is not { } userId)
        {
            return Result.Failure<UserProfileDto>(UserErrors.Unauthorized);
        }

        // ProjectToType generates a single LEFT JOIN SQL query via Tenant navigation property.
        // FullName, Roles and IsImpersonating are runtime-only — set via `with` after the query.
        var user = await dbContext
            .Users.AsNoTracking()
            .Where(u => u.Id == userId)
            .ProjectToType<UserProfileDto>()
            .FirstOrDefaultAsync(cancellationToken);

        if (user is null)
        {
            return Result.Failure<UserProfileDto>(UserErrors.NotFound(userId));
        }

        // Roles come from UserManager — can change without re-login (not in DB projection)
        var roles = await userManager.GetRolesAsync(userId);

        // Resolve impersonator's display name when this is an impersonated session.
        // IgnoreQueryFilters(["TenantFilter"]): during impersonation the tenant context is that of
        // the impersonated user, so the TenantFilter would exclude the SuperAdmin (TenantId = null).
        // Only TenantFilter needs bypassing — the SuperAdmin is always active (not soft-deleted).
        // EF Core 10 named-filter syntax: selectively disables only the TenantFilter.
        string? impersonatorName = null;
        if (currentUser.ImpersonatorId is { } impersonatorId)
        {
            impersonatorName = await dbContext
                .Users.IgnoreQueryFilters([QueryFilters.Tenant])
                .Where(u => u.Id == impersonatorId && u.TenantId == null)
                .Select(u => (u.FirstName + " " + u.LastName).Trim())
                .FirstOrDefaultAsync(cancellationToken);
        }

        return Result.Success(
            user with
            {
                FullName = $"{user.FirstName} {user.LastName}".Trim(),
                Roles = [.. roles],
                IsImpersonating = currentUser.ImpersonatorId is not null,
                ImpersonatorName = impersonatorName,
                EnabledModules = await GetEnabledModulesAsync(user.TenantId, cancellationToken),
                ComplianceEnabled =
                    user.TenantId is not null
                    && !await dbContext.TenantSettings.AnyAsync(s => !s.ComplianceEnabled, cancellationToken),
            }
        );
    }

    /// <summary>
    /// The modules the tenant may open, by name — the same reading of the same cached snapshot the endpoint-group
    /// module gate enforces (<see cref="SubscriptionStatusDto.EffectiveModules"/>), so menu gating and endpoint gating
    /// share one truth. The plan's modules, a VIP's too; empty when the user has no tenant (SuperAdmin) or the tenant has no plan.
    /// </summary>
    private async Task<IReadOnlyList<TenantModules>> GetEnabledModulesAsync(
        int? tenantId,
        CancellationToken cancellationToken
    )
    {
        if (tenantId is not { } id)
            return [];

        var status = await subscriptionStatus.GetStatusAsync(id, cancellationToken);
        return status.EffectiveModules();
    }
}
