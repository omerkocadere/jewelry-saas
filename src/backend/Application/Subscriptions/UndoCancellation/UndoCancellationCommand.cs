using KuyumSmart.Application.Subscriptions.Common;
using KuyumSmart.Domain.Subscriptions;

namespace KuyumSmart.Application.Subscriptions.UndoCancellation;

/// <summary>
/// Undo a pending "cancel at period end" flag without requiring a new payment.
/// Resets CancelAtPeriodEnd=false and clears CancellationReason.
/// The subscription continues normally — no new billing period is created.
/// Use when a cancellation was scheduled by mistake or the tenant has renewed their commitment.
/// </summary>
public sealed record UndoCancellationCommand(int TenantId) : ICommand;

public sealed class UndoCancellationCommandHandler(
    IApplicationDbContext dbContext,
    SubscriptionStatusChangeNotifier statusChangeNotifier
) : ICommandHandler<UndoCancellationCommand>
{
    public async Task<Result> Handle(UndoCancellationCommand request, CancellationToken cancellationToken)
    {
        // The platform's request: the tenant it names, read across tenants.
        var subscription = await dbContext
            .Subscriptions.AcrossTenants()
            .ForTenant(request.TenantId, PeriodIncludeStrategy.None)
            .SingleOrDefaultAsync(cancellationToken);

        if (subscription is null)
        {
            return Result.Failure(SubscriptionErrors.NotFound);
        }

        if (!subscription.CancelAtPeriodEnd)
        {
            return Result.Failure(SubscriptionErrors.NotScheduledForCancellation);
        }

        subscription.UndoCancellation();

        await dbContext.SaveChangesAsync(cancellationToken);

        await statusChangeNotifier.NotifyChangedAsync(request.TenantId);

        return Result.Success();
    }
}
