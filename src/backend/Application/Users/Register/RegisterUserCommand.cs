using KuyumSmart.Application.Common.Options;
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
    string? LastName = null
) : ICommand<int>;

public sealed class RegisterUserCommandHandler(
    IUserManager userManager,
    IApplicationDbContext dbContext,
    IOptions<SubscriptionOptions> subscriptionOptions,
    TimeProvider timeProvider
) : ICommandHandler<RegisterUserCommand, int>
{
    private readonly SubscriptionOptions _subscriptionOptions = subscriptionOptions.Value;

    public async Task<Result<int>> Handle(RegisterUserCommand request, CancellationToken cancellationToken)
    {
        // Check before entering the transaction — avoids creating a Tenant unnecessarily.
        // IsEmailTakenAsync covers soft-deleted accounts via IgnoreQueryFilters() internally.
        if (await userManager.IsEmailTakenAsync(request.Email, cancellationToken: cancellationToken))
            return Result.Failure<int>(UserErrors.EmailAlreadyExists);

        // Retry-on-failure is enabled, so the manual transaction must run through the execution strategy
        // as a single retriable unit (otherwise EF throws "does not support user-initiated transactions").
        // All work here is DB-only, so a transient-failure replay is safe.
        var strategy = dbContext.Database.CreateExecutionStrategy();

        return await strategy.ExecuteAsync(async () =>
        {
            // Start each retry attempt from clean state so a transient-failure replay can't double-insert.
            // Safe here: the email pre-check above is read-only; every entity below is built inside this
            // delegate (tenant, settings, user, store, subscription).
            dbContext.ChangeTracker.Clear();

            await using var transaction = await dbContext.BeginTransactionAsync(cancellationToken);

            // 1. Create Tenant first
            var tenant = new Tenant { Name = request.TenantName, ContactEmail = request.Email };

            dbContext.Tenants.Add(tenant);
            await dbContext.SaveChangesAsync(cancellationToken);

            // 1b. Create TenantSettings (1:1 with Tenant) — staged, flushed with Store+Subscription below
            var settings = new TenantSettings { TenantId = tenant.Id, PreferredCurrency = request.PreferredCurrency };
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
            var defaultPlan = await dbContext.SubscriptionPlans.FirstOrDefaultAsync(p => p.IsActive, cancellationToken);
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

            await dbContext.SaveChangesAsync(cancellationToken);

            await transaction.CommitAsync(cancellationToken);

            return Result.Success(user.Id);
        });
    }
}
