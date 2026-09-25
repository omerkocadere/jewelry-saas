using KuyumSmart.Application.Vaults.Common;
using KuyumSmart.Domain.AiStudio.Credits;
using KuyumSmart.Domain.Stores;
using KuyumSmart.Domain.Subscriptions;
using KuyumSmart.Domain.Tenants;
using KuyumSmart.Domain.Users;

namespace KuyumSmart.Application.Tenants.Common;

/// <summary>Input for <see cref="TenantProvisioningService"/>. The plan itself is not passed here —
/// callers supply a resolver (see <c>ProvisionAsync</c>) that runs inside the transaction, so the
/// selection/validation policy stays with the caller while the loaded plan is tracked in the right scope.</summary>
public sealed record TenantProvisioning(
    string TenantName,
    string StoreName,
    string AdminEmail,
    string AdminPassword,
    string? AdminFirstName,
    string? AdminLastName,
    DisplayCurrency PreferredCurrency,
    BillingCycle BillingCycle,
    int SeatCount,
    bool IsTrial
);

public sealed record ProvisionedTenant(int TenantId, int UserId);

/// <summary>
/// Shared tenant-provisioning core used by self-service registration (RegisterUserCommand — currently
/// disabled via Registration:Enabled) and SuperAdmin tenant creation (CreateTenantCommand).
/// Creates Tenant → TenantSettings → admin user (TenantAdmin role) → first Store and its kasa →
/// Subscription (+ optional welcome credit) in one transaction, so a tenant never exists without a
/// subscription, nor a store without a kasa.
/// </summary>
public sealed class TenantProvisioningService(
    IUserManager userManager,
    IApplicationDbContext dbContext,
    ILocalizer localizer,
    IOptions<SubscriptionOptions> subscriptionOptions,
    IOptions<WelcomeCreditOptions> welcomeCreditOptions,
    TimeProvider timeProvider
)
{
    private readonly SubscriptionOptions _subscriptionOptions = subscriptionOptions.Value;
    private readonly WelcomeCreditOptions _welcomeCredit = welcomeCreditOptions.Value;

    /// <param name="planResolver">Resolves the subscription plan the tenant is put on. Invoked INSIDE the
    /// transaction so the loaded plan is EF-tracked in the same scope as the subscription graph — the caller
    /// keeps its selection/validation policy (by-id, cheapest, …) without any change-tracker hazard.</param>
    public async Task<Result<ProvisionedTenant>> ProvisionAsync(
        TenantProvisioning request,
        Func<CancellationToken, Task<Result<SubscriptionPlan>>> planResolver,
        CancellationToken cancellationToken
    )
    {
        // Check before entering the transaction — avoids creating a Tenant unnecessarily.
        // IsEmailTakenAsync covers soft-deleted accounts via IgnoreQueryFilters() internally.
        if (await userManager.IsEmailTakenAsync(request.AdminEmail, cancellationToken: cancellationToken))
            return Result.Failure<ProvisionedTenant>(UserErrors.EmailAlreadyExists);

        // All work here is DB-only, so a transient-failure replay (handled by the execution strategy inside
        // ExecuteInTransactionAsync) is safe.
        return await dbContext.ExecuteInTransactionAsync<ProvisionedTenant>(
            async ct =>
            {
                // 0. Resolve the plan INSIDE the transaction. ExecuteInTransactionAsync clears the change
                //    tracker on entry (and on every retry), so resolving here guarantees the plan is tracked
                //    in this transaction's scope — the graph-Add below then only wires the FK, never tries to
                //    re-insert it. Loading it outside and passing the entity in would detach it at Clear().
                var planResult = await planResolver(ct);
                if (planResult.IsFailure)
                    return Result.Failure<ProvisionedTenant>(planResult.Error);
                var plan = planResult.Value;

                // 1. Create Tenant first
                var tenant = new Tenant { Name = request.TenantName, ContactEmail = request.AdminEmail };

                dbContext.Tenants.Add(tenant);
                await dbContext.SaveChangesAsync(ct);

                // 1b. Create TenantSettings (1:1 with Tenant) — staged, flushed with Store+Subscription below
                var settings = new TenantSettings
                {
                    TenantId = tenant.Id,
                    PreferredCurrency = request.PreferredCurrency,
                };
                dbContext.TenantSettings.Add(settings);

                // 2. Create the admin user with TenantId
                var createResult = await userManager.CreateUserAsync(
                    request.AdminEmail,
                    request.AdminPassword,
                    request.AdminFirstName ?? string.Empty,
                    request.AdminLastName ?? string.Empty,
                    null,
                    tenant.Id
                );

                if (createResult.IsFailure)
                {
                    return Result.Failure<ProvisionedTenant>(createResult.Error);
                }

                var user = createResult.Value;

                // 3. Assign Admin role (first user of tenant is admin)
                var roleResult = await userManager.AddToRoleAsync(user, Roles.TenantAdmin);
                if (roleResult.IsFailure)
                {
                    return Result.Failure<ProvisionedTenant>(UserErrors.RoleAssignmentFailed);
                }

                // 4. Create the Store and its kasa. TenantId is explicit on both: neither caller has a
                //    tenant for the interceptor to derive — the kasa takes it from the store.
                var store = new Store { Name = request.StoreName, TenantId = tenant.Id };
                dbContext.Stores.Add(store);
                StoreKasa.OpenInNewTenant(dbContext, localizer, store);

                // 5. Create the subscription on the resolved plan — trial or paid.
                var today = timeProvider.GetUtcToday();

                var subscription = request.IsTrial
                    ? Subscription.StartTrial(
                        tenant.Id,
                        plan,
                        request.BillingCycle,
                        today,
                        _subscriptionOptions.DefaultTrialDays,
                        _subscriptionOptions.GracePeriodDays,
                        request.SeatCount
                    )
                    : Subscription.Create(tenant.Id, plan, request.BillingCycle, today, request.SeatCount);

                dbContext.Subscriptions.Add(subscription);

                // 6. Welcome-credit gift (config-driven): a short-lived promo lot so the new jeweler can try
                //    AI Studio before buying. Trial tenants only — a paid (SuperAdmin-provisioned) tenant has
                //    already committed, so the try-before-you-buy incentive doesn't apply. No Payment row —
                //    the PromoGrant transaction type is the audit trail. Explicit TenantId: neither an
                //    anonymous registrant nor the SuperAdmin caller has a tenant for the interceptor to
                //    derive. Only Add() here — the final SaveChangesAsync below flushes this together with
                //    Store/Subscription in one round-trip.
                if (_welcomeCredit.Enabled && request.IsTrial)
                {
                    var (lot, transaction) = CreditGrant.Create(
                        tenant.Id,
                        _welcomeCredit.Credits,
                        timeProvider.GetUtcNow(),
                        _welcomeCredit.ValidityDays,
                        CreditSource.Promo,
                        new CreditLotSnapshot("Hoş geldin hediyesi", UnitPrice: 0m, PaymentId: null),
                        description: "Welcome gift on tenant creation"
                    );
                    dbContext.CreditLots.Add(lot);
                    dbContext.CreditTransactions.Add(transaction);
                }

                await dbContext.SaveChangesAsync(ct);

                return Result.Success(new ProvisionedTenant(tenant.Id, user.Id));
            },
            cancellationToken
        );
    }
}
