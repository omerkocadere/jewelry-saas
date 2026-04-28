using KuyumSmart.Domain.Subscriptions;

namespace KuyumSmart.Application.SubscriptionPlans.Update;

public sealed record UpdateSubscriptionPlanCommand(
    int Id,
    string Name,
    TenantModules EnabledModules,
    decimal PricePerSeat,
    int? DefaultProductLimit
) : ICommand, ICacheInvalidating
{
    IReadOnlyCollection<string> ICacheInvalidating.InvalidationTags => [CacheTags.SubscriptionPlans];
}

public sealed class UpdateSubscriptionPlanCommandHandler(IApplicationDbContext dbContext)
    : ICommandHandler<UpdateSubscriptionPlanCommand>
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

        plan.Update(trimmed, request.EnabledModules, request.PricePerSeat, request.DefaultProductLimit);

        await dbContext.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}
