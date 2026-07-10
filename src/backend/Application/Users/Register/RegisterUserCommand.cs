using KuyumSmart.Application.Common.Interfaces.Security;
using KuyumSmart.Domain.AiStudio.Credits;
using KuyumSmart.Domain.Stores;
using KuyumSmart.Domain.Subscriptions;
using KuyumSmart.Domain.Tenants;
using KuyumSmart.Domain.Users;

namespace KuyumSmart.Application.Users.Register;

/// <summary>
/// Command to register a new user with their first tenant and store.
/// Creates: Tenant → User (with TenantId) → Store (with TenantId) → Trial Subscription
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
) : ICommand<int>;

public sealed class RegisterUserCommandHandler(
    IUserManager userManager,
    IApplicationDbContext dbContext,
    IOptions<SubscriptionOptions> subscriptionOptions,
    IOptions<WelcomeCreditOptions> welcomeCreditOptions,
    ITurnstileVerifier turnstileVerifier,
    TimeProvider timeProvider
) : ICommandHandler<RegisterUserCommand, int>
{
    private readonly SubscriptionOptions _subscriptionOptions = subscriptionOptions.Value;
    private readonly WelcomeCreditOptions _welcomeCredit = welcomeCreditOptions.Value;

    public async Task<Result<int>> Handle(RegisterUserCommand request, CancellationToken cancellationToken)
    {
        // Human check FIRST — before any DB work. Blocks scripted sign-ups from farming the welcome-credit
        // grant (per-IP rate limiting can't: attackers rotate IPs). No-op when Turnstile is disabled in config.
        if (!await turnstileVerifier.VerifyAsync(request.TurnstileToken, cancellationToken))
            return Result.Failure<int>(UserErrors.CaptchaFailed);

        // Check before entering the transaction — avoids creating a Tenant unnecessarily.
        // IsEmailTakenAsync covers soft-deleted accounts via IgnoreQueryFilters() internally.
        if (await userManager.IsEmailTakenAsync(request.Email, cancellationToken: cancellationToken))
            return Result.Failure<int>(UserErrors.EmailAlreadyExists);

        // All work here is DB-only, so a transient-failure replay (handled by the execution strategy inside
        // ExecuteInTransactionAsync) is safe.
        return await dbContext.ExecuteInTransactionAsync<int>(
            async ct =>
            {
                // 1. Create Tenant first
                var tenant = new Tenant { Name = request.TenantName, ContactEmail = request.Email };

                dbContext.Tenants.Add(tenant);
                await dbContext.SaveChangesAsync(ct);

                // 1b. Create TenantSettings (1:1 with Tenant) — staged, flushed with Store+Subscription below
                var settings = new TenantSettings
                {
                    TenantId = tenant.Id,
                    PreferredCurrency = request.PreferredCurrency,
                };
                dbContext.TenantSettings.Add(settings);

                // 2. Create User with TenantId
                var createResult = await userManager.CreateUserAsync(
                    request.Email,
                    request.Password,
                    request.FirstName ?? string.Empty,
                    request.LastName ?? string.Empty,
                    null,
                    tenant.Id
                );

                if (createResult.IsFailure)
                {
                    return Result.Failure<int>(createResult.Error);
                }

                var user = createResult.Value;

                // 3. Assign Admin role (first user of tenant is admin)
                var roleResult = await userManager.AddToRoleAsync(user, Roles.TenantAdmin);
                if (roleResult.IsFailure)
                {
                    return Result.Failure<int>(UserErrors.RoleAssignmentFailed);
                }

                // 4. Create Store with TenantId
                var store = new Store { Name = request.StoreName, TenantId = tenant.Id };
                dbContext.Stores.Add(store);

                // 5. Create trial subscription on the active default plan, Monthly billing.
                var defaultPlan = await dbContext.SubscriptionPlans.FirstOrDefaultAsync(p => p.IsActive, ct);
                if (defaultPlan is null)
                    return Result.Failure<int>(SubscriptionPlanErrors.NotFound);

                var subscription = Subscription.StartTrial(
                    tenant.Id,
                    defaultPlan,
                    BillingCycle.Monthly,
                    timeProvider.GetUtcToday(),
                    _subscriptionOptions.DefaultTrialDays,
                    _subscriptionOptions.GracePeriodDays
                );

                dbContext.Subscriptions.Add(subscription);

                // 6. Welcome-credit gift (config-driven): a short-lived promo lot so the new jeweler can try
                //    AI Studio before buying. No Payment row — the PromoGrant transaction type is the audit
                //    trail. Explicit TenantId: there is no current-user tenant yet for the interceptor to
                //    derive. Only Add() here — the final SaveChangesAsync below flushes this together with
                //    Store/Subscription in one round-trip.
                if (_welcomeCredit.Enabled)
                {
                    var (lot, transaction) = CreditGrant.Create(
                        tenant.Id,
                        _welcomeCredit.Credits,
                        timeProvider.GetUtcNow(),
                        _welcomeCredit.ValidityDays,
                        CreditSource.Promo,
                        new CreditLotSnapshot("Hoş geldin hediyesi", UnitPrice: 0m, PaymentId: null),
                        description: "Welcome gift on registration"
                    );
                    dbContext.CreditLots.Add(lot);
                    dbContext.CreditTransactions.Add(transaction);
                }

                await dbContext.SaveChangesAsync(ct);

                return Result.Success(user.Id);
            },
            cancellationToken
        );
    }
}
