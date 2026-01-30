using KuyumSmart.Domain.Users;

namespace KuyumSmart.Application.Admin.Impersonate;

/// <summary>
/// Response DTO for impersonation containing tokens and user info.
/// </summary>
public record ImpersonationResponse(
    string AccessToken,
    string RefreshToken,
    int ExpiresIn,
    int ImpersonatedUserId,
    string ImpersonatedUserName,
    string ImpersonatedUserEmail,
    int TenantId,
    string TenantName
);

/// <summary>
/// Command to impersonate a user as SuperAdmin.
/// Generates new bearer tokens for the target user with impersonator claim.
/// </summary>
public record ImpersonateUserCommand(int UserId) : ICommand<ImpersonationResponse>;

/// <summary>
/// Handler for ImpersonateUserCommand.
/// Validates SuperAdmin permission and generates tokens for target user.
/// </summary>
public sealed class ImpersonateUserCommandHandler(
    ICurrentUser currentUser,
    IUserManager userManager,
    ITokenService tokenService,
    IApplicationDbContext dbContext
) : ICommandHandler<ImpersonateUserCommand, ImpersonationResponse>
{
    public async Task<Result<ImpersonationResponse>> Handle(
        ImpersonateUserCommand request,
        CancellationToken cancellationToken
    )
    {
        // Only SuperAdmin can impersonate
        if (!currentUser.IsSuperAdmin)
        {
            return Result.Failure<ImpersonationResponse>(ImpersonationErrors.NotSuperAdmin);
        }

        // Find the target user via userManager (proper abstraction)
        var targetUser = await userManager.FindByIdAsync(request.UserId);

        if (targetUser is null)
        {
            return Result.Failure<ImpersonationResponse>(ImpersonationErrors.UserNotFound);
        }

        // Cannot impersonate SuperAdmin users
        var roles = await userManager.GetRolesAsync(targetUser.Id);
        if (roles.Contains(Roles.SuperAdmin))
        {
            return Result.Failure<ImpersonationResponse>(ImpersonationErrors.CannotImpersonateSuperAdmin);
        }

        // Target user must belong to a tenant
        if (!targetUser.TenantId.HasValue)
        {
            return Result.Failure<ImpersonationResponse>(ImpersonationErrors.UserHasNoTenant);
        }

        // Get tenant info
        var tenant = await dbContext.Tenants.FirstOrDefaultAsync(
            t => t.Id == targetUser.TenantId.Value,
            cancellationToken
        );

        if (tenant is null)
        {
            return Result.Failure<ImpersonationResponse>(ImpersonationErrors.TenantNotFound);
        }

        // Generate tokens with impersonator claim (for audit trail)
        // Uses TokenService - token generation is a separate concern from user management
        var tokensResult = await tokenService.GenerateBearerTokensAsync(targetUser, impersonatorId: currentUser.UserId);

        if (tokensResult.IsFailure)
        {
            return Result.Failure<ImpersonationResponse>(tokensResult.Error);
        }

        var (AccessToken, RefreshToken, ExpiresIn) = tokensResult.Value;

        return new ImpersonationResponse(
            AccessToken: AccessToken,
            RefreshToken: RefreshToken,
            ExpiresIn: ExpiresIn,
            ImpersonatedUserId: targetUser.Id,
            ImpersonatedUserName: $"{targetUser.FirstName} {targetUser.LastName}".Trim(),
            ImpersonatedUserEmail: targetUser.Email ?? string.Empty,
            TenantId: tenant.Id,
            TenantName: tenant.Name
        );
    }
}
