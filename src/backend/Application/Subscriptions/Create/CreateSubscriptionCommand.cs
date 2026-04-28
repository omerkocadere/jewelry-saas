using KuyumSmart.Application.Common.Options;
using KuyumSmart.Application.Subscriptions.Common;
using KuyumSmart.Domain.Subscriptions;
using Microsoft.Extensions.Options;

namespace KuyumSmart.Application.Subscriptions.Create;

public sealed record CreateSubscriptionCommand(
    int TenantId,
    int PlanId,
    BillingCycle BillingCycle,
    int SeatCount,
    decimal? MonthlyDiscount,
    int? ProductLimitOverride,
    bool IsTrial = false
) : ICommand<int>;

public sealed class CreateSubscriptionCommandHandler(
    IApplicationDbContext dbContext,
    IOptions<SubscriptionOptions> options,
    ISubscriptionStatusChangeNotifier statusChangeNotifier,
    TimeProvider timeProvider
) : ICommandHandler<CreateSubscriptionCommand, int>
{
    private readonly SubscriptionOptions _options = options.Value;

    public async Task<Result<int>> Handle(CreateSubscriptionCommand request, CancellationToken cancellationToken)
    {
        // The unique constraint on Subscriptions(TenantId) enforces one subscription per tenant.
        var subscriptionExists = await dbContext
            .Subscriptions.ForTenant(request.TenantId, PeriodIncludeStrategy.None)
            .AnyAsync(cancellationToken);

        if (subscriptionExists)
            return Result.Failure<int>(SubscriptionErrors.TenantAlreadyHasSubscription);

        var plan = await dbContext.SubscriptionPlans.FirstOrDefaultAsync(
            p => p.Id == request.PlanId,
            cancellationToken
        );
        if (plan is null)
            return Result.Failure<int>(SubscriptionPlanErrors.NotFound);
        if (!plan.IsActive)
            return Result.Failure<int>(SubscriptionPlanErrors.Inactive);

        var today = timeProvider.GetUtcToday();

        var subscription = request.IsTrial
            ? Subscription.StartTrial(
                request.TenantId,
                plan,
                request.BillingCycle,
                today,
                _options.DefaultTrialDays,
                _options.GracePeriodDays,
                request.SeatCount
            )
            : Subscription.Create(request.TenantId, plan, request.BillingCycle, today, request.SeatCount);

        if (request.MonthlyDiscount.HasValue || request.ProductLimitOverride.HasValue)
        {
            var discount = request.MonthlyDiscount ?? 0m;
            var grossMonthly = request.SeatCount * plan.PricePerSeat;
            if (discount > grossMonthly)
                return Result.Failure<int>(SubscriptionErrors.DiscountExceedsGross(discount, grossMonthly));

            subscription.SetMonthlyDiscountAndProductLimit(discount, request.ProductLimitOverride);
        }

        dbContext.Subscriptions.Add(subscription);

        await dbContext.SaveChangesAsync(cancellationToken);

        await statusChangeNotifier.NotifyChangedAsync(request.TenantId);

        return Result.Success(subscription.Id);
    }
}
