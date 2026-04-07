using KuyumSmart.Application.Common.Options;
using KuyumSmart.Application.Subscriptions.Common;
using KuyumSmart.Domain.Payments;
using KuyumSmart.Domain.Subscriptions;
using Microsoft.Extensions.Options;

namespace KuyumSmart.Application.Subscriptions.RecordPayment;

/// <summary>
/// Record a payment and update subscription period with fair billing logic.
/// Supports multiplier (e.g., 2-month, 3-month, yearly payments).
/// IsSupplementary=true: records a payment only, no new period (e.g., upgrade price difference).
/// </summary>
public sealed record RecordPaymentCommand(
    int TenantId,
    decimal Amount,
    int PeriodCount, // Multiplier: 1=1 month, 3=3 months, 12=yearly. Ignored when IsSupplementary=true.
    bool IsSupplementary, // True = supplementary payment (e.g., upgrade price difference), no new period created.
    PaymentMethod PaymentMethod,
    string? TransactionReference = null,
    string? Notes = null
) : ICommand<int>;

public sealed partial class RecordPaymentCommandHandler(
    IApplicationDbContext dbContext,
    IOptions<SubscriptionOptions> options,
    ISubscriptionStatusChangeNotifier statusChangeNotifier,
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

        // CRITICAL: Payments are only accepted for tenants that have an existing subscription.
        // Use SingleOrDefaultAsync — unique index guarantees exactly one subscription per tenant.
        var subscription = await dbContext
            .Subscriptions.ForTenant(request.TenantId, PeriodIncludeStrategy.All)
            .SingleOrDefaultAsync(cancellationToken);

        if (subscription is null)
        {
            return Result.Failure<int>(SubscriptionErrors.NotFound);
        }

        // Idempotency: Prevent duplicate payment for the same bank receipt.
        // Must run BEFORE the CancelAtPeriodEnd auto-reset so retries of already-recorded payments
        // return DuplicateTransactionReference even when CancelAtPeriodEnd would have been reset.
        if (!string.IsNullOrWhiteSpace(request.TransactionReference))
        {
            var duplicateExists = await dbContext.Payments.AnyAsync(
                p => p.TenantId == request.TenantId && p.TransactionReference == request.TransactionReference,
                cancellationToken
            );

            if (duplicateExists)
            {
                return Result.Failure<int>(SubscriptionErrors.DuplicateTransactionReference);
            }
        }

        // When a new billing period payment arrives for a cancel-scheduled subscription, the admin
        // is explicitly choosing to continue — treat the payment as an undo of the cancellation.
        // Supplementary payments (IsSupplementary=true) never create a new period so they do NOT
        // reset the cancellation flag.
        if (!request.IsSupplementary && subscription.CancelAtPeriodEnd)
        {
            subscription.CancelAtPeriodEnd = false;
            subscription.CancellationReason = null;
        }

        var now = timeProvider.GetUtcNow();
        var payment = new Payment
        {
            TenantId = request.TenantId,
            Amount = request.Amount,
            PaidAt = now,
            PaymentMethod = request.PaymentMethod,
            TransactionReference = request.TransactionReference,
            InvoiceUrl = null,
            Notes = request.Notes,
        };

        // Always track the payment entity explicitly — EF graph traversal is
        // unreliable when the period is newly created and not yet in the change tracker.
        dbContext.Payments.Add(payment);

        if (!request.IsSupplementary)
        {
            // Standard payment: create a new billing period
            var today = DateOnly.FromDateTime(now.UtcDateTime);
            var newPeriod = subscription.CreatePeriodForPayment(
                request.Amount,
                request.PeriodCount,
                _options.GracePeriodDays,
                today
            );
            payment.Period = newPeriod;
            dbContext.SubscriptionPeriods.Add(newPeriod);

            payment.Notes ??= $"{request.PeriodCount}x {subscription.BillingCycle} period(s)";

            LogPaymentRecorded(request.TenantId, request.Amount, newPeriod.PeriodStart, newPeriod.PeriodEnd);
        }
        else
        {
            // Supplementary payment: record payment only, no new period.
            // Used for upgrade price differences, partial payments, etc.
            // Link to the latest period for reporting/UI grouping.
            var latestPeriod = subscription.Periods.OrderByDescending(p => p.PeriodStart).FirstOrDefault();

            if (latestPeriod is null)
            {
                // Cannot create a supplementary payment without an existing billing period.
                // Supplementary = "top-up for an existing period"; no period = nothing to supplement.
                return Result.Failure<int>(SubscriptionErrors.NoPeriodToSupplement);
            }

            payment.Period = latestPeriod;

            LogSupplementaryPaymentRecorded(request.TenantId, request.Amount);
        }

        await dbContext.SaveChangesAsync(cancellationToken);

        await statusChangeNotifier.NotifyChangedAsync(request.TenantId);

        return Result.Success(payment.Id);
    }

    [LoggerMessage(
        LogLevel.Information,
        "Payment recorded: Tenant {TenantId}, Amount {Amount}, Period {PeriodStart} - {PeriodEnd}"
    )]
    private partial void LogPaymentRecorded(int tenantId, decimal amount, DateOnly periodStart, DateOnly periodEnd);

    [LoggerMessage(LogLevel.Information, "Supplementary payment recorded: Tenant {TenantId}, Amount {Amount}")]
    private partial void LogSupplementaryPaymentRecorded(int tenantId, decimal amount);
}
