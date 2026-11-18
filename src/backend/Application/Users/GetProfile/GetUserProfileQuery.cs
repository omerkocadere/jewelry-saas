using KuyumSmart.Application.OrderTracking.Dhl;
using KuyumSmart.Application.Users.Common;
using KuyumSmart.Domain.Subscriptions;
using KuyumSmart.Domain.Users;

namespace KuyumSmart.Application.Users.GetProfile;

public sealed record GetUserProfileQuery : IQuery<UserProfileDto>, ITenantScoped, IOpenToSuperAdmin;

public sealed class GetUserProfileQueryHandler(
    ICurrentUser currentUser,
    IApplicationDbContext dbContext,
    IUserManager userManager,
    ISubscriptionStatusService subscriptionStatus,
    IIdentityDirectory directory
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

        // Resolve impersonator's display name when this is an impersonated session. The request is the
        // impersonated tenant's, and the SuperAdmin is no row of it: the directory reads the platform account.
        string? impersonatorName = null;
        if (currentUser.ImpersonatorId is { } impersonatorId)
        {
            impersonatorName = await directory.GetPlatformUserDisplayNameAsync(impersonatorId, cancellationToken);
        }

        var enabledModules = await GetEnabledModulesAsync(user.TenantId, cancellationToken);

        return Result.Success(
            user with
            {
                FullName = $"{user.FirstName} {user.LastName}".Trim(),
                Roles = [.. roles],
                IsImpersonating = currentUser.ImpersonatorId is not null,
                ImpersonatorName = impersonatorName,
                EnabledModules = enabledModules,
                ComplianceEnabled =
                    user.TenantId is not null && await dbContext.IsComplianceEnabledAsync(cancellationToken),
                // The switch is read only where the plan holds the order panel: the screens it opens are that module's.
                DhlExportOn =
                    enabledModules.Contains(TenantModules.OrderTracking)
                    && await DhlSwitch.IsOnAsync(dbContext, cancellationToken),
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
