using KuyumSmart.Application.SubscriptionPlans.Common;
using KuyumSmart.Domain.Subscriptions;

namespace KuyumSmart.Application.SubscriptionPlans.Create;

public sealed record CreateSubscriptionPlanCommand(
    string Name,
    IReadOnlyList<TenantModules> EnabledModules,
    decimal PricePerSeat,
    int? DefaultProductLimit
) : ICommand<int>, ISubscriptionPlanFields, ICacheInvalidating
{
    IReadOnlyCollection<string> ICacheInvalidating.InvalidationTags => [CacheTags.SubscriptionPlans];
}

public sealed class CreateSubscriptionPlanCommandHandler(IApplicationDbContext dbContext)
    : ICommandHandler<CreateSubscriptionPlanCommand, int>
{
    public async Task<Result<int>> Handle(CreateSubscriptionPlanCommand request, CancellationToken cancellationToken)
    {
        var trimmed = request.Name.Trim();

        var nameTaken = await dbContext.SubscriptionPlans.AnyAsync(p => p.Name == trimmed, cancellationToken);
        if (nameTaken)
            return Result.Failure<int>(SubscriptionPlanErrors.NameAlreadyExists(trimmed));

        var plan = SubscriptionPlan.Create(
            trimmed,
            request.EnabledModules.Combine(),
            request.PricePerSeat,
            request.DefaultProductLimit
        );

        dbContext.SubscriptionPlans.Add(plan);
        await dbContext.SaveChangesAsync(cancellationToken);

        return Result.Success(plan.Id);
    }
}
