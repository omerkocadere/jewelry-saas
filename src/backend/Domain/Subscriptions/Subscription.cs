using KuyumSmart.Domain.SubscriptionPeriods;

namespace KuyumSmart.Domain.Subscriptions;

/// <summary>
/// Tenant subscription: tracks plan, billing cycle, and periods.
/// Status is computed from dates — never stored.
/// </summary>
public sealed class Subscription : BaseAuditableEntity<int>, ITenantEntity
{
    public int TenantId { get; set; } // ITenantEntity requires set — used by TenantEntityInterceptor
    public SubscriptionPlan Plan { get; private set; }
    public BillingCycle BillingCycle { get; private set; }
    public DateOnly StartedAt { get; init; }

    /// <summary>
    /// When <c>true</c>, skips grace/suspension on period expiry and transitions directly to Inactive.
    /// A new-period payment auto-resets this flag. Use the UndoCancellation command to reset without payment.
    /// </summary>
    public bool CancelAtPeriodEnd { get; private set; }

    public string? CancellationReason { get; private set; }

    public IReadOnlyCollection<SubscriptionPeriod> Periods => _periods.AsReadOnly();
    private readonly List<SubscriptionPeriod> _periods = [];

    // ─── Factories ────────────────────────────────────────────────────────────

    /// <summary>Creates a subscription with no active period. First payment activates service via RecordPayment.</summary>
    public static Subscription Create(
        int tenantId,
        SubscriptionPlan plan,
        BillingCycle billingCycle,
        DateOnly startDate
    )
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(tenantId);

        return new Subscription
        {
            TenantId = tenantId,
            Plan = plan,
            BillingCycle = billingCycle,
            StartedAt = startDate,
        };
    }

    /// <summary>Creates a subscription with a free trial period already attached.</summary>
    public static Subscription StartTrial(
        int tenantId,
        SubscriptionPlan plan,
        BillingCycle billingCycle,
        DateOnly startDate,
        int trialDays,
        int gracePeriodDays
    )
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(trialDays);
        ArgumentOutOfRangeException.ThrowIfNegative(gracePeriodDays);

        var subscription = Create(tenantId, plan, billingCycle, startDate);

        subscription._periods.Add(
            new SubscriptionPeriod
            {
                Subscription = subscription,
                PeriodStart = startDate,
                PeriodEnd = startDate.AddDays(trialDays - 1),
                GracePeriodEnd = startDate.AddDays(trialDays - 1 + gracePeriodDays),
                Amount = 0,
                PlanSnapshot = plan,
                IsTrial = true,
            }
        );

        return subscription;
    }

    // ─── Domain Logic ─────────────────────────────────────────────────────────

    /// <summary>Changes plan and billing cycle. Takes effect immediately; existing period snapshots are not modified.</summary>
    public void UpdatePlan(SubscriptionPlan plan, BillingCycle billingCycle)
    {
        Plan = plan;
        BillingCycle = billingCycle;
    }

    /// <summary>Schedules cancellation at end of current period. Bypasses grace/suspension; tenant retains access until PeriodEnd.</summary>
    public void Cancel(string? reason)
    {
        CancelAtPeriodEnd = true;
        CancellationReason = reason;
    }

    /// <summary>Clears the cancellation flag. Subscription continues normally — no new billing period is created.</summary>
    public void UndoCancellation()
    {
        CancelAtPeriodEnd = false;
        CancellationReason = null;
    }

    /// <summary>
    /// Computes the subscription status at a given date. Single source of truth for all status calculations.
    /// <para>1. No current period → Inactive</para>
    /// <para>2. Non-trial with no payments → Inactive</para>
    /// <para>3. Trial expired → Inactive (no grace window)</para>
    /// <para>4. CancelAtPeriodEnd and period expired → Inactive</para>
    /// <para>5. referenceDate ≤ PeriodEnd → Active</para>
    /// <para>6. referenceDate ≤ GracePeriodEnd → Overdue</para>
    /// <para>7. referenceDate ≤ GracePeriodEnd + suspension → Suspended</para>
    /// <para>8. Else → Inactive</para>
    /// </summary>
    public SubscriptionStatusSnapshot GetStatusSnapshot(int suspensionBufferDays, DateOnly referenceDate)
    {
        var currentPeriod = GetCurrentPeriod(suspensionBufferDays, referenceDate);

        if (currentPeriod is null)
            return Inactive(isTrial: false, currentPeriod: null);

        // Non-trial unpaid periods are inactive (trial periods with Amount=0 are exempt)
        if (!currentPeriod.IsTrial && currentPeriod.Payments.Count == 0)
            return Inactive(isTrial: false, currentPeriod);

        // Trials expire immediately at PeriodEnd — no grace or suspension window
        if (currentPeriod.IsTrial && referenceDate > currentPeriod.PeriodEnd)
            return Inactive(isTrial: true, currentPeriod);

        // Cancelled subscriptions skip grace/suspension and go directly to Inactive
        if (CancelAtPeriodEnd && referenceDate > currentPeriod.PeriodEnd)
            return Inactive(isTrial: false, currentPeriod);

        var suspensionEnd = currentPeriod.GracePeriodEnd.AddDays(suspensionBufferDays);

        var status = referenceDate switch
        {
            _ when referenceDate <= currentPeriod.PeriodEnd => SubscriptionStatus.Active,
            _ when referenceDate <= currentPeriod.GracePeriodEnd => SubscriptionStatus.Overdue,
            _ when referenceDate <= suspensionEnd => SubscriptionStatus.Suspended,
            _ => SubscriptionStatus.Inactive,
        };

        var accessLevel = status switch
        {
            SubscriptionStatus.Active or SubscriptionStatus.Overdue => AccessLevel.Full,
            SubscriptionStatus.Suspended => AccessLevel.ReadOnly,
            _ => AccessLevel.PaymentOnly,
        };

        int? daysRemaining = status switch
        {
            SubscriptionStatus.Active => currentPeriod.PeriodEnd.DayNumber - referenceDate.DayNumber,
            SubscriptionStatus.Overdue => currentPeriod.GracePeriodEnd.DayNumber - referenceDate.DayNumber,
            SubscriptionStatus.Suspended => suspensionEnd.DayNumber - referenceDate.DayNumber,
            _ => null,
        };

        return new SubscriptionStatusSnapshot(status, accessLevel, daysRemaining, currentPeriod.IsTrial, currentPeriod);
    }

    /// <summary>
    /// Creates a paid period with fair billing and adds it to this subscription.
    /// If today is within the last period's grace window, service continues from PeriodEnd+1.
    /// Otherwise a fresh period starts today (gap is forgiven).
    /// </summary>
    public SubscriptionPeriod CreatePeriodForPayment(
        decimal amount,
        int periodCount,
        int gracePeriodDays,
        DateOnly today
    )
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(periodCount);
        ArgumentOutOfRangeException.ThrowIfNegative(gracePeriodDays);
        ArgumentOutOfRangeException.ThrowIfNegative(amount);

        // A new period payment resets the cancellation flag — tenant chose to continue.
        CancelAtPeriodEnd = false;
        CancellationReason = null;

        var lastPeriod = GetLatestValidPeriod();

        // Within grace → continue seamlessly; no history or beyond grace → fresh start (gap forgiven)
        var periodStart =
            lastPeriod is not null && today <= lastPeriod.GracePeriodEnd ? lastPeriod.PeriodEnd.AddDays(1) : today;

        var cycleMonths = (int)BillingCycle;
        var periodEnd = periodStart.AddMonths(cycleMonths * periodCount).AddDays(-1);

        var period = new SubscriptionPeriod
        {
            Subscription = this,
            PeriodStart = periodStart,
            PeriodEnd = periodEnd,
            GracePeriodEnd = periodEnd.AddDays(gracePeriodDays),
            Amount = amount,
            PlanSnapshot = Plan,
            IsTrial = false,
        };

        _periods.Add(period);

        return period;
    }

    /// <summary>Returns the latest paid or trial period. Used for fair billing start-date calculation.</summary>
    public SubscriptionPeriod? GetLatestValidPeriod() =>
        _periods.Where(p => p.Payments.Count > 0 || p.IsTrial).MaxBy(p => p.PeriodEnd);

    // ─── Private Helpers ──────────────────────────────────────────────────────

    private SubscriptionPeriod? GetCurrentPeriod(int suspensionBufferDays, DateOnly referenceDate) =>
        _periods
            .Where(p =>
                referenceDate >= p.PeriodStart && referenceDate <= p.GracePeriodEnd.AddDays(suspensionBufferDays)
            )
            .MaxBy(p => p.PeriodStart);

    private static SubscriptionStatusSnapshot Inactive(bool isTrial, SubscriptionPeriod? currentPeriod) =>
        new(SubscriptionStatus.Inactive, AccessLevel.PaymentOnly, DaysRemaining: null, isTrial, currentPeriod);
}
