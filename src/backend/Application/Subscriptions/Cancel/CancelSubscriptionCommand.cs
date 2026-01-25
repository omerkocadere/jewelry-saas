using KuyumSmart.Application.Subscriptions.Common;
using KuyumSmart.Application.Subscriptions.Events;
using KuyumSmart.Domain.Subscriptions;

namespace KuyumSmart.Application.Subscriptions.Cancel;

/// <summary>
/// Cancel subscription auto-renewal.
/// Subscription remains active until current period + grace expires.
/// After expiry, no new period will be created (manual SuperAdmin action required to reactivate).
/// </summary>
public sealed record CancelSubscriptionCommand(int TenantId, string? Reason = null) : ICommand;

public sealed class CancelSubscriptionCommandHandler(IApplicationDbContext dbContext, IPublisher publisher)
    : ICommandHandler<CancelSubscriptionCommand>
{
    public async Task<Result> Handle(CancelSubscriptionCommand request, CancellationToken cancellationToken)
    {
        var subscription = await dbContext
            .Subscriptions.WhereActiveTenant(request.TenantId)
            .SingleOrDefaultAsync(cancellationToken);

        if (subscription is null)
        {
            return Result.Failure(SubscriptionErrors.NotFound);
        }

        // Check if already cancelled
        if (subscription.CancelAtPeriodEnd)
        {
            return Result.Failure(SubscriptionErrors.AlreadyCancelled);
        }

        // Set cancellation flag - prevents auto-renewal
        subscription.CancelAtPeriodEnd = true;
        subscription.CancellationReason = request.Reason;

        await dbContext.SaveChangesAsync(cancellationToken);

        // Invalidate cache to reflect new status
        await publisher.Publish(new SubscriptionStatusChangedEvent(request.TenantId), cancellationToken);

        return Result.Success();
    }
}
