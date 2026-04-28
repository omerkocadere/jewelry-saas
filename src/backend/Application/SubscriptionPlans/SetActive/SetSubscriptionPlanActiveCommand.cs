using KuyumSmart.Domain.Subscriptions;

namespace KuyumSmart.Application.SubscriptionPlans.SetActive;

/// <summary>
/// Activate or deactivate a subscription plan. Deactivation is a soft retirement: existing
/// subscriptions on the plan keep working until they switch plans. New tenants cannot be
/// assigned to an inactive plan (enforced at assignment via <c>SubscriptionPlanErrors.Inactive</c>).
/// </summary>
public sealed record SetSubscriptionPlanActiveCommand(int Id, bool IsActive) : ICommand, ICacheInvalidating
{
    IReadOnlyCollection<string> ICacheInvalidating.InvalidationTags => [CacheTags.SubscriptionPlans];
}

public sealed class SetSubscriptionPlanActiveCommandHandler(IApplicationDbContext dbContext)
    : ICommandHandler<SetSubscriptionPlanActiveCommand>
{
    public async Task<Result> Handle(SetSubscriptionPlanActiveCommand request, CancellationToken cancellationToken)
    {
        var plan = await dbContext.SubscriptionPlans.FirstOrDefaultAsync(p => p.Id == request.Id, cancellationToken);
        if (plan is null)
            return Result.Failure(SubscriptionPlanErrors.NotFound);

        if (plan.IsActive == request.IsActive)
            return Result.Success();

        if (request.IsActive)
            plan.Activate();
        else
            plan.Deactivate();

        await dbContext.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}
