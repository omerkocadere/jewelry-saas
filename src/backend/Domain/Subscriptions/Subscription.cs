using KuyumSmart.Domain.SubscriptionPeriods;

namespace KuyumSmart.Domain.Subscriptions;

/// <summary>
/// Tenant subscription: tracks plan reference, seat count, billing cycle, and periods.
/// Status is computed from dates — never stored. Pricing is per-seat: Plan defines the
/// default per-seat price and module set. The tenant may receive a flat per-month
/// negotiated discount (<see cref="MonthlyDiscount"/>) and/or a product-limit override.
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

    /// <summary>
    /// Flat per-month discount applied to the gross monthly amount
    /// (<c>SeatCount × Plan.PricePerSeat</c>). Defaults to 0 (no discount).
    /// Stored in the same currency as <c>Plan.PricePerSeat</c>.
    /// </summary>
    public decimal MonthlyDiscount { get; private set; }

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
        decimal monthlyDiscount = 0m,
        int? productLimitOverride = null
    )
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(tenantId);
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(seatCount);
        ArgumentOutOfRangeException.ThrowIfNegative(monthlyDiscount);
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
            MonthlyDiscount = monthlyDiscount,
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
                EnabledModulesSnapshot = plan.EnabledModules,
                SeatCountSnapshot = seatCount,
                EffectivePricePerSeatSnapshot = 0m,
                MonthlyDiscountSnapshot = 0m,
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

    /// <summary>
    /// Updates the per-tenant flat monthly discount and product-limit override.
    /// Pass <c>0</c> to clear the discount; pass <c>null</c> to clear the product-limit override
    /// and fall back to the plan default.
    /// </summary>
    public void SetMonthlyDiscountAndProductLimit(decimal monthlyDiscount, int? productLimitOverride)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(monthlyDiscount);
        if (productLimitOverride is < 1)
            throw new ArgumentOutOfRangeException(nameof(productLimitOverride));

        MonthlyDiscount = monthlyDiscount;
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

    /// <summary>Per-seat price from the active plan. The flat <see cref="MonthlyDiscount"/> is applied separately to the gross total.</summary>
    public decimal GetEffectivePricePerSeat() => Plan?.PricePerSeat ?? 0m;

    /// <summary>
    /// Net monthly amount actually charged: <c>SeatCount × Plan.PricePerSeat - MonthlyDiscount</c>,
    /// floored at zero. Used as the base for renewal computation and for /mo display.
    /// </summary>
    public decimal GetMonthlyNetAmount()
    {
        var gross = SeatCount * GetEffectivePricePerSeat();
        var net = gross - MonthlyDiscount;
        return net < 0m ? 0m : net;
    }

    /// <summary>Product cap: tenant override if set, else plan default. <c>null</c> = unlimited.</summary>
    public int? GetEffectiveProductLimit() => ProductLimitOverride ?? Plan?.DefaultProductLimit;

    /// <summary>
    /// Modules the tenant has access to: exactly the plan's. Core is a module like any other — a
    /// marketplace-only plan sells the online-orders screens without the counter.
    /// </summary>
    public TenantModules GetEffectiveModules() => Plan?.EnabledModules ?? TenantModules.None;

    /// <summary>
    /// Price of one billing period: <c>monthlyNet × cycleMonths</c>, where
    /// <c>monthlyNet = seats × pricePerSeat - monthlyDiscount</c>, with the yearly discount percentage
    /// applied on yearly cycles, rounded to cents.
    /// </summary>
    public decimal ComputePeriodAmount(decimal yearlyDiscountPercentage)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(yearlyDiscountPercentage);

        var gross = GetMonthlyNetAmount() * (int)BillingCycle;
        var discountFactor = BillingCycle == BillingCycle.Yearly ? 1m - (yearlyDiscountPercentage / 100m) : 1m;

        return decimal.Round(gross * discountFactor, 2);
    }

    /// <summary>
    /// Auto-computed amount for a normal renewal of <paramref name="periodCount"/> periods. Each period is
    /// priced and rounded on its own, so N periods cost exactly N × <see cref="ComputePeriodAmount"/> — the
    /// payment form multiplies the server's per-period figure and lands on the same cent.
    /// </summary>
    public decimal ComputeRenewalAmount(int periodCount, decimal yearlyDiscountPercentage)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(periodCount);

        return ComputePeriodAmount(yearlyDiscountPercentage) * periodCount;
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

        // Non-trial unpaid periods are inactive.
        // Zero-amount (free/promo) periods are exempt — no payment is ever required.
        if (!currentPeriod.IsTrial && currentPeriod.Amount > 0 && currentPeriod.Payments.Count == 0)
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

        var periodStart = GetNextPeriodStart(today).Date;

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
            MonthlyDiscountSnapshot = MonthlyDiscount,
            IsTrial = false,
        };

        _periods.Add(period);

        return period;
    }

    /// <summary>Returns the latest paid or trial period. Used for fair billing start-date calculation.</summary>
    public SubscriptionPeriod? GetLatestValidPeriod() =>
        _periods.Where(p => p.Payments.Count > 0 || p.IsTrial).MaxBy(p => p.PeriodEnd);

    /// <summary>
    /// Where the next paid period would start under fair billing, given <paramref name="today"/>: inside
    /// the last valid period's grace window it continues from PeriodEnd + 1; otherwise it's a fresh start
    /// today (the gap is forgiven). Single source of truth shared by <see cref="CreatePeriodForPayment"/>
    /// and the payment-preview DTO, so the client preview can never drift from what a payment actually does.
    /// </summary>
    public NextPeriodStart GetNextPeriodStart(DateOnly today)
    {
        var lastPeriod = GetLatestValidPeriod();
        return lastPeriod is not null && today <= lastPeriod.GracePeriodEnd
            ? new NextPeriodStart(lastPeriod.PeriodEnd.AddDays(1), IsFreshStart: false)
            : new NextPeriodStart(today, IsFreshStart: true);
    }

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
