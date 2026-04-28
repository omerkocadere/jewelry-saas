using KuyumSmart.Application.SubscriptionPlans.Common;

namespace KuyumSmart.Application.SubscriptionPlans.GetAll;

/// <summary>
/// SuperAdmin-facing list of subscription plans (active and inactive).
/// </summary>
public sealed record GetAllSubscriptionPlansQuery : IQuery<IReadOnlyList<SubscriptionPlanDto>>, ICacheableQuery
{
    string ICacheableQuery.CacheKey => "subscription-plans:all";
    TimeSpan? ICacheableQuery.Expiration => TimeSpan.FromHours(1);
    IReadOnlyCollection<string>? ICacheableQuery.Tags => [CacheTags.SubscriptionPlans];
}

internal sealed class GetAllSubscriptionPlansQueryHandler(IApplicationDbContext dbContext)
    : IQueryHandler<GetAllSubscriptionPlansQuery, IReadOnlyList<SubscriptionPlanDto>>
{
    public async Task<Result<IReadOnlyList<SubscriptionPlanDto>>> Handle(
        GetAllSubscriptionPlansQuery request,
        CancellationToken cancellationToken
    )
    {
        var plans = await dbContext
            .SubscriptionPlans.AsNoTracking()
            .OrderByDescending(p => p.IsActive)
            .ThenBy(p => p.PricePerSeat)
            .Select(p => new SubscriptionPlanDto
            {
                Id = p.Id,
                Name = p.Name,
                EnabledModules = p.EnabledModules,
                PricePerSeat = p.PricePerSeat,
                DefaultProductLimit = p.DefaultProductLimit,
                IsActive = p.IsActive,
            })
            .ToListAsync(cancellationToken);

        return Result.Success<IReadOnlyList<SubscriptionPlanDto>>(plans);
    }
}
