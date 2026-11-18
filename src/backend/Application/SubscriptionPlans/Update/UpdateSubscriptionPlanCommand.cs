using KuyumSmart.Application.SubscriptionPlans.Common;
using KuyumSmart.Domain.Subscriptions;

namespace KuyumSmart.Application.SubscriptionPlans.Update;

public sealed record UpdateSubscriptionPlanCommand(
    int Id,
    string Name,
    IReadOnlyList<TenantModules> EnabledModules,
    int? DefaultProductLimit
) : ICommand, ISubscriptionPlanFields, ICacheInvalidating
{
    IReadOnlyCollection<string> ICacheInvalidating.InvalidationTags => [CacheTags.SubscriptionPlans];
}

public sealed class UpdateSubscriptionPlanCommandHandler(
    IApplicationDbContext dbContext,
    SubscriptionStatusChangeNotifier statusChangeNotifier
) : ICommandHandler<UpdateSubscriptionPlanCommand>
{
    public async Task<Result> Handle(UpdateSubscriptionPlanCommand request, CancellationToken cancellationToken)
    {
        var plan = await dbContext.SubscriptionPlans.FirstOrDefaultAsync(p => p.Id == request.Id, cancellationToken);
        if (plan is null)
            return Result.Failure(SubscriptionPlanErrors.NotFound);

        var trimmed = request.Name.Trim();

        if (!string.Equals(plan.Name, trimmed, StringComparison.Ordinal))
        {
            var nameTaken = await dbContext.SubscriptionPlans.AnyAsync(
                p => p.Id != request.Id && p.Name == trimmed,
                cancellationToken
            );
            if (nameTaken)
                return Result.Failure(SubscriptionPlanErrors.NameAlreadyExists(trimmed));
        }

        // Taking a module away closes its screens for every tenant on the plan at once; adding one is harmless.
        // Counted across tenants, as the fan-out below reads them: the platform stands in no tenant, and through the
        // filter both would find none, letting the module go and leaving every tenant's cached status stale.
        var modules = request.EnabledModules.Combine();
        var removed = plan.EnabledModules & ~modules;
        if (removed != TenantModules.None)
        {
            var tenantsOnPlan = await dbContext
                .Subscriptions.AcrossTenants()
                .CountAsync(s => s.PlanId == plan.Id, cancellationToken);
            if (tenantsOnPlan > 0)
                return Result.Failure(SubscriptionPlanErrors.ModuleInUse(tenantsOnPlan));
        }

        plan.Update(trimmed, modules, request.DefaultProductLimit);

        await dbContext.SaveChangesAsync(cancellationToken);

        // The plan definition itself changed (modules/limit) — every tenant currently bound to it has a
        // cached SubscriptionStatusDto (up to 24h TTL) that now reflects the OLD plan. Editing a subscription's
        // own record already re-notifies its one tenant (see UpdateSubscriptionCommand); a plan edit fans out to
        // ALL tenants on it, or module changes wouldn't take effect until the cache's midnight TTL fallback.
        var affectedTenantIds = await dbContext
            .Subscriptions.AcrossTenants()
            .Where(s => s.PlanId == plan.Id)
            .Select(s => s.TenantId)
            .ToListAsync(cancellationToken);

        // Fan out concurrently: each notification only invalidates that tenant's cached subscription status
        // (best-effort, never throws, touches no DbContext), so there is no shared state or ordering constraint
        // forcing them to run one after another — WhenAll collapses N cache round-trips into one wall-clock wait.
        await Task.WhenAll(affectedTenantIds.Select(statusChangeNotifier.NotifyChangedAsync));

        return Result.Success();
    }
}
