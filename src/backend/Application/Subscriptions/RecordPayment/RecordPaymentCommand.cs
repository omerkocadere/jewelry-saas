using KuyumSmart.Application.Subscriptions.Common;
using KuyumSmart.Domain.Payments;
using KuyumSmart.Domain.Subscriptions;

namespace KuyumSmart.Application.Subscriptions.RecordPayment;

/// <summary>
/// Record a payment and update subscription period with fair billing logic.
/// Standard payments open <see cref="PeriodCount"/> periods at <see cref="Amount"/> — what the platform agreed with
/// this tenant for them, 0 for a tenant that pays nothing. Every tenant is on a price of its own, so nothing computes
/// it. Supplementary payments (IsSupplementary=true): <see cref="Amount"/> is added to the latest period, no new period
/// is created.
/// </summary>
public sealed record RecordPaymentCommand(
    int TenantId,
    int PeriodCount,
    bool IsSupplementary,
    PaymentMethod PaymentMethod,
    decimal? Amount = null,
    string? TransactionReference = null,
    string? Notes = null
) : ICommand<int>;

public sealed partial class RecordPaymentCommandHandler(
    IApplicationDbContext dbContext,
    IOptions<SubscriptionOptions> options,
    SubscriptionStatusChangeNotifier statusChangeNotifier,
    TimeProvider timeProvider,
    ILogger<RecordPaymentCommandHandler> logger
) : ICommandHandler<RecordPaymentCommand, int>
{
    private readonly SubscriptionOptions _options = options.Value;

    /// <summary>
    /// Window within which a second identical reference-less standard payment is treated as an
    /// accidental resubmission (double-click / network retry) rather than a genuine new payment.
    /// </summary>
    private static readonly TimeSpan DuplicatePaymentWindow = TimeSpan.FromMinutes(2);

    public async Task<Result<int>> Handle(RecordPaymentCommand request, CancellationToken cancellationToken)
    {
        // CRITICAL: unique index guarantees exactly one subscription per tenant.
        // The platform's request: the tenant it names, read across tenants.
        var subscription = await dbContext
            .Subscriptions.AcrossTenants()
            .ForTenant(request.TenantId, PeriodIncludeStrategy.All)
            .SingleOrDefaultAsync(cancellationToken);

        if (subscription is null)
        {
            return Result.Failure<int>(SubscriptionErrors.NotFound);
        }

        // The amount is the admin's to say, for both kinds: every tenant is on a price of its own, so the plan's
        // seats-times-price figure prices nothing and is not read here.
        // Supplementary: money added to a period already open — more than nothing.
        // Standard:      what these periods cost this tenant — 0 for one that pays nothing, but said: an amount
        //                left out is not a period given free.
        if (request.IsSupplementary && request.Amount is not > 0)
            return Result.Failure<int>(SubscriptionErrors.SupplementaryAmountRequired);
        if (request.Amount is not { } amount || amount < 0)
            return Result.Failure<int>(SubscriptionErrors.AmountRequired);

        // The validator's 36 is three years only on a monthly cycle; the cycle is known from here on.
        if (!request.IsSupplementary && request.PeriodCount > subscription.MaxPeriodsPerPayment)
            return Result.Failure<int>(SubscriptionErrors.PeriodCountTooLarge(subscription.MaxPeriodsPerPayment));

        // Idempotency: Prevent duplicate payment for the same bank receipt.
        // Must run BEFORE the CancelAtPeriodEnd auto-reset so retries of already-recorded payments
        // return DuplicateTransactionReference even when CancelAtPeriodEnd would have been reset.
        if (!string.IsNullOrWhiteSpace(request.TransactionReference))
        {
            var duplicateExists = await dbContext
                .Payments.AcrossTenants()
                .AnyAsync(
                    p => p.TenantId == request.TenantId && p.TransactionReference == request.TransactionReference,
                    cancellationToken
                );

            if (duplicateExists)
            {
                return Result.Failure<int>(SubscriptionErrors.DuplicateTransactionReference);
            }
        }
        else if (!request.IsSupplementary)
        {
            // Reference-less standard payments have no unique-index backstop, so a double-submit
            // (double-click, network retry) would mint a SECOND billing period and hand the tenant
            // a duplicate service window. Guard accidental resubmission with a short dedupe window;
            // a genuinely separate same-amount payment can still be recorded by attaching a reference.
            var since = timeProvider.GetUtcNow() - DuplicatePaymentWindow;
            var recentDuplicateExists = await dbContext
                .Payments.AcrossTenants()
                .AnyAsync(
                    p =>
                        p.TenantId == request.TenantId
                        && p.Purpose == PaymentPurpose.Subscription
                        && p.Amount == amount
                        && p.PaidAt >= since,
                    cancellationToken
                );

            if (recentDuplicateExists)
                return Result.Failure<int>(SubscriptionErrors.DuplicatePayment);
        }

        var now = timeProvider.GetUtcNow();
        var payment = new Payment
        {
            TenantId = request.TenantId,
            Purpose = PaymentPurpose.Subscription,
            Amount = amount,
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
            // Standard payment: create a new billing period. For a cancel-scheduled subscription this is
            // the admin choosing to continue, and CreatePeriodForPayment clears the cancellation — after
            // reading it to decide where the period starts, since a cancelled subscription had no grace
            // window to continue from. Not cleared here first for that reason. Supplementary payments
            // never create a period, so they leave the flag alone.
            var today = DateOnly.FromDateTime(now.UtcDateTime);
            var newPeriod = subscription.CreatePeriodForPayment(
                amount,
                request.PeriodCount,
                _options.GracePeriodDays,
                today
            );
            payment.Period = newPeriod;
            dbContext.SubscriptionPeriods.Add(newPeriod);

            payment.Notes ??= $"{request.PeriodCount}x {subscription.BillingCycle} period(s)";

            LogPaymentRecorded(request.TenantId, amount, newPeriod.PeriodStart, newPeriod.PeriodEnd);
        }
        else
        {
            // Supplementary payment: record payment only, no new period.
            // Used for upgrade price differences, partial payments, etc.
            // Link to the latest period for reporting/UI grouping.
            var latestPeriod = subscription.Periods.MaxBy(p => p.PeriodStart);

            if (latestPeriod is null)
            {
                // Cannot create a supplementary payment without an existing billing period.
                // Supplementary = "top-up for an existing period"; no period = nothing to supplement.
                return Result.Failure<int>(SubscriptionErrors.NoPeriodToSupplement);
            }

            payment.Period = latestPeriod;

            LogSupplementaryPaymentRecorded(request.TenantId, amount);
        }

        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException) when (!string.IsNullOrWhiteSpace(request.TransactionReference))
        {
            // The filtered unique index on (TenantId, TransactionReference) rejected a concurrent
            // insert that slipped past the AnyAsync pre-check above (classic TOCTOU under parallel
            // submits). Translate to the clean 409 instead of letting the raw DbUpdateException
            // surface as a 500.
            return Result.Failure<int>(SubscriptionErrors.DuplicateTransactionReference);
        }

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
