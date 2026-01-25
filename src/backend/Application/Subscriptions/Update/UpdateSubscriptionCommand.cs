using KuyumSmart.Application.Subscriptions.Common;
using KuyumSmart.Application.Subscriptions.Events;
using KuyumSmart.Domain.Subscriptions;

namespace KuyumSmart.Application.Subscriptions.Update;

/// <summary>
/// Change subscription plan and/or billing cycle (takes effect immediately).
/// Supports upgrade, downgrade, and billing cycle changes.
///
/// This command is the ONLY way to modify plan or billing cycle - no separate ChangeBillingCycle command exists.
///
/// Downgrade Pattern (Grandfather Clause):
/// - Mevcut veri korunur (ürünler silinmez)
/// - Yeni ekleme bloklanır eğer limit aşılmışsa (over-limit durumda)
/// - Örnek: Pro (1000) → Basic (100) geçiş, 500 mevcut ürün korunur
///   → 500 ürün düzenlenebilir/silinebilir
///   → Yeni ürün eklemesi bloklanır (500 > 100)
///
/// Billing Cycle Change:
/// - Monthly ↔ Yearly switching supported
/// - Changes take effect immediately on current period
/// - Next period uses new billing cycle
///
/// Referans: GitHub, Notion, Slack downgrade pattern'ı
/// </summary>
public sealed record UpdateSubscriptionCommand(int TenantId, SubscriptionPlan NewPlan, BillingCycle NewBillingCycle)
    : ICommand;

public sealed class UpdateSubscriptionCommandHandler(IApplicationDbContext dbContext, IPublisher publisher)
    : ICommandHandler<UpdateSubscriptionCommand>
{
    public async Task<Result> Handle(UpdateSubscriptionCommand request, CancellationToken cancellationToken)
    {
        var subscription = await dbContext
            .Subscriptions.WhereActiveTenant(request.TenantId)
            .SingleOrDefaultAsync(cancellationToken);

        if (subscription is null)
        {
            return Result.Failure(SubscriptionErrors.NotFound);
        }

        // Validate at least one change requested
        if (request.NewPlan == subscription.Plan && request.NewBillingCycle == subscription.BillingCycle)
        {
            return Result.Failure(SubscriptionErrors.UpdateNoChange);
        }

        // Validate plan change (if requested)
        if (request.NewPlan != subscription.Plan)
        {
            // Allow both upgrade AND downgrade (Grandfather Clause pattern)
            // Downgrade: mevcut veri korunur, yeni ekleme bloklanır eğer over-limit
            subscription.Plan = request.NewPlan;

            // Update ALL existing periods' plan snapshot
            // Reason: When upgrading mid-period with advance payments, store owner collects price difference for all future periods
            // Example: Jan-Mar paid (Basic 299₺ each), upgrade to Pro in Jan → Owner collects 700₺ for Feb + 700₺ for Mar
            // All periods must reflect Pro plan since full Pro price has been collected
            foreach (var period in subscription.Periods)
            {
                period.PlanSnapshot = request.NewPlan;
            }
        }

        // Update billing cycle (if requested)
        if (subscription.BillingCycle != request.NewBillingCycle)
        {
            subscription.BillingCycle = request.NewBillingCycle;
        }

        await dbContext.SaveChangesAsync(cancellationToken);

        // Invalidate cache (limits/pricing changed)
        await publisher.Publish(new SubscriptionStatusChangedEvent(request.TenantId), cancellationToken);

        return Result.Success();
    }
}
