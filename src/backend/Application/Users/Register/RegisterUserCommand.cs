using KuyumSmart.Application.Common.Interfaces.Security;
using KuyumSmart.Application.Subscriptions.Common;
using KuyumSmart.Application.Tenants.Common;
using KuyumSmart.Domain.Subscriptions;
using KuyumSmart.Domain.Users;

namespace KuyumSmart.Application.Users.Register;

/// <summary>
/// Command to register a new user with their first tenant and store — the anonymous self-service
/// counterpart of CreateTenantCommand. Gated by Registration:Enabled (currently off: onboarding is
/// sales-led, tenants are provisioned by SuperAdmin). Provisioning itself lives in
/// <see cref="TenantProvisioningService"/>: Tenant → User → Store → Trial Subscription.
/// </summary>
public sealed record RegisterUserCommand(
    string TenantName,
    string StoreName,
    string Email,
    string Password,
    DisplayCurrency PreferredCurrency = DisplayCurrency.TRY,
    string? FirstName = null,
    string? LastName = null,
    string? TurnstileToken = null
) : ICommand<int>, ICacheInvalidating
{
    // Creating a tenant must invalidate the SuperAdmin tenant-autocomplete cache — same contract as
    // CreateTenantCommand, since both funnel through TenantProvisioningService.
    IReadOnlyCollection<string> ICacheInvalidating.InvalidationTags => [CacheTags.Tenants];
}

public sealed class RegisterUserCommandHandler(
    IApplicationDbContext dbContext,
    IOptions<RegistrationOptions> registrationOptions,
    ITurnstileVerifier turnstileVerifier,
    TenantProvisioningService provisioningService
) : ICommandHandler<RegisterUserCommand, int>
{
    public async Task<Result<int>> Handle(RegisterUserCommand request, CancellationToken cancellationToken)
    {
        // Kill switch FIRST — self-service registration is currently closed (sales-led onboarding).
        // Flip Registration:Enabled in config to reopen public sign-up without code changes.
        if (!registrationOptions.Value.Enabled)
            return Result.Failure<int>(UserErrors.RegistrationDisabled);

        // Human check before any DB work. Blocks scripted sign-ups from farming the welcome-credit
        // grant (per-IP rate limiting can't: attackers rotate IPs). No-op when Turnstile is disabled in config.
        if (!await turnstileVerifier.VerifyAsync(request.TurnstileToken, cancellationToken))
            return Result.Failure<int>(UserErrors.CaptchaFailed);

        // Self-service sign-ups always start a Monthly trial on the cheapest active plan (deterministic
        // entry tier). The resolver runs inside the provisioning transaction, so the plan is tracked there.
        var result = await provisioningService.ProvisionAsync(
            new TenantProvisioning(
                request.TenantName,
                request.StoreName,
                request.Email,
                request.Password,
                request.FirstName,
                request.LastName,
                request.PreferredCurrency,
                BillingCycle.Monthly,
                SeatCount: 1,
                IsTrial: true
            ),
            dbContext.ResolveDefaultActivePlanAsync,
            cancellationToken
        );

        return result.Map(provisioned => provisioned.UserId);
    }
}
