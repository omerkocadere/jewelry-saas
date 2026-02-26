using KuyumSmart.Domain.Users;

namespace KuyumSmart.Application.Admin.Impersonate;

/// <summary>
/// HTTP response DTO for impersonation — metadata only, no tokens.
/// Cookie is set server-side by SignInAsImpersonatedUserAsync; frontend gets metadata to display.
/// </summary>
public record ImpersonationMetadataResponse(
    int ImpersonatedUserId,
    string ImpersonatedUserName,
    string ImpersonatedUserEmail,
    int TenantId,
    string TenantName
);

/// <summary>
/// Impersonates a target user as SuperAdmin.
/// Validates business rules and delegates cookie setup to IUserManager.SignInAsImpersonatedUserAsync.
/// </summary>
public record ImpersonateUserCommand(int UserId) : ICommand<ImpersonationMetadataResponse>;

public sealed class ImpersonateUserCommandHandler(
    ICurrentUser currentUser,
    IUserManager userManager,
    IApplicationDbContext dbContext
) : ICommandHandler<ImpersonateUserCommand, ImpersonationMetadataResponse>
{
    public async Task<Result<ImpersonationMetadataResponse>> Handle(
        ImpersonateUserCommand request,
        CancellationToken cancellationToken
    )
    {
        if (!currentUser.IsSuperAdmin)
            return Result.Failure<ImpersonationMetadataResponse>(ImpersonationErrors.NotSuperAdmin);

        var targetUser = await userManager.FindByIdAsync(request.UserId);
        if (targetUser is null)
            return Result.Failure<ImpersonationMetadataResponse>(ImpersonationErrors.UserNotFound);

        var roles = await userManager.GetRolesAsync(targetUser.Id);
        if (roles.Contains(Roles.SuperAdmin))
            return Result.Failure<ImpersonationMetadataResponse>(ImpersonationErrors.CannotImpersonateSuperAdmin);

        if (targetUser.TenantId is not { } tenantId)
            return Result.Failure<ImpersonationMetadataResponse>(ImpersonationErrors.UserHasNoTenant);

        var tenant = await dbContext.Tenants.FirstOrDefaultAsync(t => t.Id == tenantId, cancellationToken);
        if (tenant is null)
            return Result.Failure<ImpersonationMetadataResponse>(ImpersonationErrors.TenantNotFound);

        if (currentUser.UserId is not { } adminId)
            return Result.Failure<ImpersonationMetadataResponse>(ImpersonationErrors.NotSuperAdmin);

        var signInResult = await userManager.SignInAsImpersonatedUserAsync(targetUser.Id, adminId, cancellationToken);
        if (signInResult.IsFailure)
            return Result.Failure<ImpersonationMetadataResponse>(signInResult.Error);

        return new ImpersonationMetadataResponse(
            ImpersonatedUserId: targetUser.Id,
            ImpersonatedUserName: $"{targetUser.FirstName} {targetUser.LastName}".Trim(),
            ImpersonatedUserEmail: targetUser.Email ?? string.Empty,
            TenantId: tenant.Id,
            TenantName: tenant.Name
        );
    }
}
