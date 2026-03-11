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

public sealed class UpdateSubscriptionCommandHandler(
    IApplicationDbContext dbContext,
    IPublisher publisher,
    ILogger<UpdateSubscriptionCommandHandler> logger
) : ICommandHandler<UpdateSubscriptionCommand>
{
    public async Task<Result> Handle(UpdateSubscriptionCommand request, CancellationToken cancellationToken)
    {
        var subscription = await dbContext
            .Subscriptions.WhereActiveTenant(request.TenantId, PeriodIncludeStrategy.None)
            .SingleOrDefaultAsync(cancellationToken);

        if (subscription is null)
            return Result.Failure(SubscriptionErrors.NotFound);

        if (request.NewPlan == subscription.Plan && request.NewBillingCycle == subscription.BillingCycle)
            return Result.Failure(SubscriptionErrors.UpdateNoChange);

        // Plan and billing cycle changes take effect immediately on access control.
        // PlanSnapshot on existing periods is NOT updated — it records what was paid for.
        // Next payment will automatically get the new plan via CreatePeriodForPayment.
        if (request.NewPlan != subscription.Plan)
            subscription.Plan = request.NewPlan;

        if (request.NewBillingCycle != subscription.BillingCycle)
            subscription.BillingCycle = request.NewBillingCycle;

        await dbContext.SaveChangesAsync(cancellationToken);

        // Best-effort: subscription update is already committed; publish failure must not surface as command failure.
        try
        {
            await publisher.Publish(new SubscriptionStatusChangedEvent(request.TenantId), CancellationToken.None);
        }
        catch (Exception ex)
        {
            logger.LogError(
                ex,
                "Failed to publish SubscriptionStatusChangedEvent for Tenant {TenantId} after updating subscription",
                request.TenantId
            );
        }

        return Result.Success();
    }
}
