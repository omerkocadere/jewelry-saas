using KuyumSmart.Application.SubscriptionPlans.Common;
using KuyumSmart.Domain.Subscriptions;

namespace KuyumSmart.Application.SubscriptionPlans.GetAll;

/// <summary>
/// SuperAdmin-facing list of subscription plans.
/// </summary>
/// <param name="ActiveOnly">When true, returns only active plans (e.g. for dropdowns). Default: false (all plans).</param>
public sealed record GetAllSubscriptionPlansQuery(bool ActiveOnly = false)
    : IQuery<IReadOnlyList<SubscriptionPlanDto>>,
        ICacheableQuery
{
    string ICacheableQuery.CacheKey => ActiveOnly ? "subscription-plans:active" : "subscription-plans:all";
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
            .WhereIf(request.ActiveOnly, p => p.IsActive)
            .OrderByDescending(p => p.IsActive)
            .ThenBy(p => p.PricePerSeat)
            .ToListAsync(cancellationToken);

        // Mapped after the read: splitting the module flags into names is not something SQL can do.
        return Result.Success<IReadOnlyList<SubscriptionPlanDto>>([
            .. plans.Select(p => new SubscriptionPlanDto
            {
                Id = p.Id,
                Name = p.Name,
                EnabledModules = p.EnabledModules.Split(),
                PricePerSeat = p.PricePerSeat,
                DefaultProductLimit = p.DefaultProductLimit,
                IsActive = p.IsActive,
            }),
        ]);
    }
}
