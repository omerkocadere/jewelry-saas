using KuyumSmart.Application.Subscriptions.Common;
using KuyumSmart.Domain.Subscriptions;

namespace KuyumSmart.Application.Subscriptions.ChangeSeatCount;

/// <summary>
/// Change the licensed seat count for a tenant subscription.
/// Cannot reduce seats below the number of currently active users.
/// </summary>
public sealed record ChangeSeatCountCommand(int TenantId, int NewSeatCount) : ICommand;

public sealed class ChangeSeatCountCommandHandler(
    IApplicationDbContext dbContext,
    ISubscriptionLimitService limitService,
    SubscriptionStatusChangeNotifier statusChangeNotifier
) : ICommandHandler<ChangeSeatCountCommand>
{
    public async Task<Result> Handle(ChangeSeatCountCommand request, CancellationToken cancellationToken)
    {
        // The platform's request: the tenant it names, read across tenants.
        var subscription = await dbContext
            .Subscriptions.AcrossTenants()
            .ForTenant(request.TenantId, PeriodIncludeStrategy.None)
            .SingleOrDefaultAsync(cancellationToken);

        if (subscription is null)
            return Result.Failure(SubscriptionErrors.NotFound);

        if (subscription.SeatCount == request.NewSeatCount)
            return Result.Failure(SubscriptionErrors.UpdateNoChange);

        var usage = await limitService.GetCurrentUsageAsync(request.TenantId);

        var seatChangeResult = subscription.ChangeSeatCount(request.NewSeatCount, usage.UserCount);
        if (seatChangeResult.IsFailure)
            return seatChangeResult;

        await dbContext.SaveChangesAsync(cancellationToken);

        await statusChangeNotifier.NotifyChangedAsync(request.TenantId);

        return Result.Success();
    }
}
