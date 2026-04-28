using KuyumSmart.Domain.SubscriptionPeriods;

namespace KuyumSmart.Domain.Subscriptions;

/// <summary>
/// Tenant subscription: tracks plan reference, seat count, billing cycle, and periods.
/// Status is computed from dates — never stored. Pricing is per-seat: Plan defines the
/// default per-seat price and module set; the subscription may override price/product
/// limit per tenant for negotiated deals.
/// </summary>
public sealed class Subscription : BaseAuditableEntity<int>, ITenantEntity
{
    public int TenantId { get; set; } // ITenantEntity requires set — used by TenantEntityInterceptor

    /// <summary>FK to the active plan. The plan is a template; per-tenant overrides live on this entity.</summary>
    public int PlanId { get; private set; }

    /// <summary>Plan navigation. Loaded explicitly when needed for module/price resolution.</summary>
    public SubscriptionPlan? Plan { get; private set; }

    public BillingCycle BillingCycle { get; private set; }
    public DateOnly StartedAt { get; init; }

    /// <summary>Number of paid user seats. Tenant may not have more active users than this.</summary>
    public int SeatCount { get; private set; }

    /// <summary>Optional per-tenant override for the per-seat price. <c>null</c> = use Plan.PricePerSeat.</summary>
    public decimal? PricePerSeatOverride { get; private set; }

    /// <summary>Optional per-tenant override for the product cap. <c>null</c> = use Plan.DefaultProductLimit.</summary>
    public int? ProductLimitOverride { get; private set; }

    /// <summary>
    /// When <c>true</c>, skips grace/suspension on period expiry and transitions directly to Inactive.
    /// A new-period payment auto-resets this flag. Use the UndoCancellation command to reset without payment.
    /// </summary>
    public bool CancelAtPeriodEnd { get; private set; }

    public string? CancellationReason { get; private set; }

    public IReadOnlyCollection<SubscriptionPeriod> Periods => _periods.AsReadOnly();
    private readonly List<SubscriptionPeriod> _periods = [];

    private Subscription() { }

    // ─── Factories ────────────────────────────────────────────────────────────

    public static Subscription Create(
        int tenantId,
        SubscriptionPlan plan,
        BillingCycle billingCycle,
        DateOnly startDate,
        int seatCount,
        decimal? pricePerSeatOverride = null,
        int? productLimitOverride = null
    )
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(tenantId);
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(seatCount);
        if (pricePerSeatOverride is < 0)
            throw new ArgumentOutOfRangeException(nameof(pricePerSeatOverride));
        if (productLimitOverride is < 1)
            throw new ArgumentOutOfRangeException(nameof(productLimitOverride));

        return new Subscription
        {
            TenantId = tenantId,
            PlanId = plan.Id,
            Plan = plan,
            BillingCycle = billingCycle,
            StartedAt = startDate,
            SeatCount = seatCount,
            PricePerSeatOverride = pricePerSeatOverride,
            ProductLimitOverride = productLimitOverride,
        };
    }

    public static Subscription StartTrial(
        int tenantId,
        SubscriptionPlan plan,
        BillingCycle billingCycle,
        DateOnly startDate,
        int trialDays,
        int gracePeriodDays,
        int seatCount = 1
    )
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(trialDays);
        ArgumentOutOfRangeException.ThrowIfNegative(gracePeriodDays);

        var subscription = Create(tenantId, plan, billingCycle, startDate, seatCount);

        subscription._periods.Add(
            new SubscriptionPeriod
            {
                Subscription = subscription,
                PeriodStart = startDate,
                PeriodEnd = startDate.AddDays(trialDays - 1),
                GracePeriodEnd = startDate.AddDays(trialDays - 1 + gracePeriodDays),
                Amount = 0,
                PlanIdSnapshot = plan.Id,
                EnabledModulesSnapshot = plan.EnabledModules | TenantModules.Core,
                SeatCountSnapshot = seatCount,
                EffectivePricePerSeatSnapshot = 0m,
                IsTrial = true,
            }
        );

        return subscription;
    }

    // ─── Domain Logic ─────────────────────────────────────────────────────────

    /// <summary>Switches plan reference and/or billing cycle. Existing period snapshots are not modified.</summary>
    public void UpdatePlan(SubscriptionPlan plan, BillingCycle billingCycle)
    {
        ArgumentNullException.ThrowIfNull(plan);
        PlanId = plan.Id;
        Plan = plan;
        BillingCycle = billingCycle;
    }

    /// <summary>Updates per-tenant overrides. Pass <c>null</c> to clear and fall back to plan defaults.</summary>
    public void SetOverrides(decimal? pricePerSeatOverride, int? productLimitOverride)
    {
        if (pricePerSeatOverride is < 0)
            throw new ArgumentOutOfRangeException(nameof(pricePerSeatOverride));
        if (productLimitOverride is < 1)
            throw new ArgumentOutOfRangeException(nameof(productLimitOverride));

        PricePerSeatOverride = pricePerSeatOverride;
        ProductLimitOverride = productLimitOverride;
    }

    /// <summary>Changes seat count. Caller must verify <paramref name="currentActiveUsers"/> ≤ <paramref name="newSeatCount"/>.</summary>
    public Result ChangeSeatCount(int newSeatCount, int currentActiveUsers)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(newSeatCount);
        ArgumentOutOfRangeException.ThrowIfNegative(currentActiveUsers);

        if (newSeatCount < currentActiveUsers)
            return Result.Failure(SubscriptionErrors.SeatCountBelowActiveUsers(currentActiveUsers, newSeatCount));

        SeatCount = newSeatCount;
        return Result.Success();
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

    // ─── Effective value resolution ───────────────────────────────────────────

    /// <summary>Per-seat price actually charged: tenant override if set, else plan default.</summary>
    public decimal GetEffectivePricePerSeat() => PricePerSeatOverride ?? Plan?.PricePerSeat ?? 0m;

    /// <summary>Product cap: tenant override if set, else plan default. <c>null</c> = unlimited.</summary>
    public int? GetEffectiveProductLimit() => ProductLimitOverride ?? Plan?.DefaultProductLimit;

    /// <summary>Modules tenant has access to: from plan (Core always included).</summary>
    public TenantModules GetEffectiveModules() => (Plan?.EnabledModules ?? TenantModules.None) | TenantModules.Core;

    /// <summary>
    /// Auto-computed amount for a normal renewal:
    /// seats × pricePerSeat × cycleMonths × periodCount, with yearly discount applied for yearly cycles.
    /// </summary>
    public decimal ComputeRenewalAmount(int periodCount, decimal yearlyDiscountPercentage)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(periodCount);
        ArgumentOutOfRangeException.ThrowIfNegative(yearlyDiscountPercentage);

        var cycleMonths = (int)BillingCycle;
        var totalMonths = cycleMonths * periodCount;
        var gross = SeatCount * GetEffectivePricePerSeat() * totalMonths;

        if (BillingCycle == BillingCycle.Yearly && yearlyDiscountPercentage > 0)
        {
            var discountFactor = 1m - (yearlyDiscountPercentage / 100m);
            return decimal.Round(gross * discountFactor, 2);
        }

        return decimal.Round(gross, 2);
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
            PlanIdSnapshot = PlanId,
            EnabledModulesSnapshot = GetEffectiveModules(),
            SeatCountSnapshot = SeatCount,
            EffectivePricePerSeatSnapshot = GetEffectivePricePerSeat(),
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
