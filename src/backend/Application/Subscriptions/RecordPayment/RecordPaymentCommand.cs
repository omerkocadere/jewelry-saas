using KuyumSmart.Application.Common.Options;
using KuyumSmart.Application.Subscriptions.Common;
using KuyumSmart.Application.Subscriptions.Events;
using KuyumSmart.Domain.Payments;
using KuyumSmart.Domain.Subscriptions;
using Microsoft.Extensions.Options;

namespace KuyumSmart.Application.Subscriptions.RecordPayment;

/// <summary>
/// Record a payment and update subscription period with fair billing logic.
/// Supports multiplier (e.g., 2-month, 3-month, yearly payments).
/// </summary>
public sealed record RecordPaymentCommand(
    int TenantId,
    decimal Amount,
    int PeriodCount, // Multiplier: 1=1 month, 3=3 months, 12=yearly
    PaymentMethod PaymentMethod,
    string? TransactionReference = null,
    string? Notes = null
) : ICommand<int>;

public sealed class RecordPaymentCommandHandler(
    IApplicationDbContext dbContext,
    IOptions<SubscriptionOptions> options,
    IPublisher publisher,
    TimeProvider timeProvider,
    ILogger<RecordPaymentCommandHandler> logger
) : ICommandHandler<RecordPaymentCommand, int>
{
    private readonly SubscriptionOptions _options = options.Value;

    public async Task<Result<int>> Handle(RecordPaymentCommand request, CancellationToken cancellationToken)
    {
        // ══════════════════════════════════════════════════════════════════════════
        // FAIR BILLING SYSTEM - Modern SaaS Pattern
        // ══════════════════════════════════════════════════════════════════════════
        // Principles:
        // 1. Customer paid for service they used -> They keep those days
        // 2. Customer couldn't use service (suspended) -> Days are forgiven
        // 3. New customer late payment -> Start from today (gap forgiven)
        // 4. Multiplier support -> 2-month, 3-month, yearly payments
        // ══════════════════════════════════════════════════════════════════════════

        // CRITICAL: Only allow payment for ACTIVE subscriptions (EndedAt=null)
        // Cancelled subscriptions cannot receive payment - must create new subscription (reactivation)
        var subscription = await dbContext
            .Subscriptions.WhereActiveTenant(request.TenantId, PeriodIncludeStrategy.All)
            .SingleOrDefaultAsync(cancellationToken);

        if (subscription is null)
        {
            return Result.Failure<int>(SubscriptionErrors.NotFound);
        }

        var today = DateOnly.FromDateTime(timeProvider.GetUtcNow().Date);

        // ══════════════════════════════════════════════════════════════════════════
        // PERIOD CREATION - Domain handles all fair billing logic
        // ══════════════════════════════════════════════════════════════════════════
        // Domain method handles:
        // 1. First payment (new customer)
        // 2. Renewal (all periods paid, continuity check)
        // 3. Reactivation (long gap, fresh start)
        var newPeriod = subscription.CreatePeriodForPayment(
            request.Amount,
            request.PeriodCount,
            _options.GracePeriodDays,
            today
        );

        dbContext.SubscriptionPeriods.Add(newPeriod);

        // Create payment record
        var payment = new Payment
        {
            TenantId = request.TenantId,
            Amount = request.Amount,
            PaidAt = timeProvider.GetUtcNow(),
            PaymentMethod = request.PaymentMethod,
            TransactionReference = request.TransactionReference,
            InvoiceUrl = null,
            Notes = request.Notes ?? $"{request.PeriodCount}x {subscription.BillingCycle} period(s)",
        };

        // Link payment to period via navigation property
        newPeriod.Payment = payment;

        // Add period - EF Core will automatically track and add the related payment
        dbContext.SubscriptionPeriods.Add(newPeriod);
        await dbContext.SaveChangesAsync(cancellationToken);
        // Invalidate cache
        await publisher.Publish(new SubscriptionStatusChangedEvent(request.TenantId), cancellationToken);

        logger.LogInformation(
            "Payment recorded: Tenant {TenantId}, Amount {Amount}, Period {PeriodStart} - {PeriodEnd}",
            request.TenantId,
            request.Amount,
            newPeriod.PeriodStart,
            newPeriod.PeriodEnd
        );

        return Result.Success(payment.Id);
    }
}
