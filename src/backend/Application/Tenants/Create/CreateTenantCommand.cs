using KuyumSmart.Application.Subscriptions.Common;
using KuyumSmart.Application.Tenants.Common;
using KuyumSmart.Domain.Subscriptions;

namespace KuyumSmart.Application.Tenants.Create;

/// <summary>
/// Command to provision a new tenant (SuperAdmin only) — the sales-led counterpart of the
/// self-service RegisterUserCommand. Provisioning itself lives in <see cref="TenantProvisioningService"/>:
/// Tenant → TenantSettings → Admin User → Store → Subscription (trial or paid) in one transaction,
/// so a tenant never exists without a subscription.
/// </summary>
public sealed record CreateTenantCommand(
    string TenantName,
    string StoreName,
    string AdminEmail,
    string AdminPassword,
    string? AdminFirstName,
    string? AdminLastName,
    DisplayCurrency PreferredCurrency,
    int PlanId,
    BillingCycle BillingCycle,
    int SeatCount,
    bool IsTrial
) : ICommand<int>, ICacheInvalidating
{
    IReadOnlyCollection<string> ICacheInvalidating.InvalidationTags => [CacheTags.Tenants];
}

public sealed class CreateTenantCommandHandler(
    IApplicationDbContext dbContext,
    TenantProvisioningService provisioningService
) : ICommandHandler<CreateTenantCommand, int>
{
    public async Task<Result<int>> Handle(CreateTenantCommand request, CancellationToken cancellationToken)
    {
        var result = await provisioningService.ProvisionAsync(
            new TenantProvisioning(
                request.TenantName,
                request.StoreName,
                request.AdminEmail,
                request.AdminPassword,
                request.AdminFirstName,
                request.AdminLastName,
                request.PreferredCurrency,
                request.BillingCycle,
                request.SeatCount,
                request.IsTrial
            ),
            // SuperAdmin picks an explicit plan; it must exist and be active.
            ct => dbContext.ResolveActivePlanAsync(request.PlanId, ct),
            cancellationToken
        );

        return result.Map(provisioned => provisioned.TenantId);
    }
}
