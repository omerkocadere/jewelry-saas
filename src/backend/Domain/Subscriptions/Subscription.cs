using KuyumSmart.Domain.SubscriptionPeriods;

namespace KuyumSmart.Domain.Subscriptions;

/// <summary>
/// Represents a subscription for a tenant.
/// A subscription tracks the plan, billing cycle, and active status.
/// Status is computed from dates - never stored.
/// </summary>
public sealed class Subscription : BaseAuditableEntity<int>, ITenantEntity
{
    public int TenantId { get; set; }
    public SubscriptionPlan Plan { get; set; }
    public BillingCycle BillingCycle { get; set; }

    /// <summary>
    /// Date when subscription was first activated.
    /// </summary>
    public DateOnly StartedAt { get; set; }

    /// <summary>
    /// Scheduled cancellation flag — signals that the tenant will not be renewing.
    /// <para>
    /// <b>Access-level effect (manual model):</b> When <c>true</c>, the tenant's grace and suspension
    /// windows are skipped. Once the current paid period expires (<see cref="KuyumSmart.Domain.SubscriptionPeriods.SubscriptionPeriod.PeriodEnd"/>)
    /// the status transitions directly to <c>Inactive / PaymentOnly</c> without going through
    /// <c>Overdue</c> or <c>Suspended</c>. This prevents nagging warnings for tenants who have
    /// already decided to leave.
    /// </para>
    /// <para>
    /// Other behavioral effects:
    /// <list type="bullet">
    ///   <item>UI: shows an "iptale planlandı" warning banner.</item>
    ///   <item><see cref="RecordPaymentCommand" />: a new-period payment auto-resets this flag (pay-to-reactivate).</item>
    ///   <item>Supplementary payments (top-ups for an existing period) are unaffected.</item>
    /// </list>
    /// To undo without a payment: use <see cref="UndoCancellationCommand" />.
    /// </para>
    /// <para>
    /// When an automatic billing provider is integrated, this flag additionally signals the provider
    /// to stop creating new periods once the current period expires.
    /// </para>
    /// </summary>
    public bool CancelAtPeriodEnd { get; set; }

    public string? CancellationReason { get; set; }

    public IReadOnlyCollection<SubscriptionPeriod> Periods => _periods.AsReadOnly();

    /// <summary>
    /// All billing periods for this subscription.
    /// </summary>
    private readonly List<SubscriptionPeriod> _periods = [];

    /// <summary>
    /// Computes a complete status snapshot at a point in time.
    /// Single source of truth for all subscription status calculations.
    ///
    /// Logic Flow:
    /// <para>1. if (currentPeriod is null) → Inactive</para>
    /// <para>2. if (!currentPeriod.IsTrial and no payments) → Inactive</para>
    /// <para>3. if (currentPeriod.IsTrial and date &gt; PeriodEnd) → Inactive (trials have no grace window)</para>
    /// <para>4. if (CancelAtPeriodEnd and date &gt; PeriodEnd) → Inactive (clean exit, skip grace/suspension)</para>
    /// <para>5. date &lt;= PeriodEnd → Active</para>
    /// <para>6. date &lt;= GracePeriodEnd → Overdue</para>
    /// <para>7. date &lt;= Grace + Suspension → Suspended</para>
    /// <para>8. Else → Inactive</para>
    /// </summary>
    /// <param name="suspensionBufferDays">Number of days after grace period before subscription becomes inactive.</param>
    /// <param name="referenceDate">The date to check. Callers must provide an explicit date.</param>
    /// <returns>Immutable snapshot containing Status, AccessLevel, DaysRemaining, and IsTrial.</returns>
    public SubscriptionStatusSnapshot GetStatusSnapshot(int suspensionBufferDays, DateOnly referenceDate)
    {
        DateOnly date = referenceDate;

        var currentPeriod = GetCurrentPeriod(suspensionBufferDays, date);
        if (currentPeriod is null)
        {
            return new SubscriptionStatusSnapshot(
                SubscriptionStatus.Inactive,
                AccessLevel.PaymentOnly,
                DaysRemaining: null,
                IsTrial: false,
                CurrentPeriod: null
            );
        }

        // CRITICAL: Non-trial unpaid periods = Inactive (PaymentOnly access)
        // Trial periods (IsTrial=true, Amount=0) are allowed without payment
        if (!currentPeriod.IsTrial && currentPeriod.Payments.Count == 0)
        {
            return new SubscriptionStatusSnapshot(
                SubscriptionStatus.Inactive,
                AccessLevel.PaymentOnly,
                DaysRemaining: null,
                currentPeriod.IsTrial,
                currentPeriod
            );
        }

        // Trial periods have no Overdue/Suspended window — once the trial's PeriodEnd passes the subscription
        // is immediately Inactive. GracePeriodEnd is stored but intentionally ignored for status computation.
        // ApplyStatusFilter excludes IsTrial from Overdue/Suspended, so this must align.
        if (currentPeriod.IsTrial && date > currentPeriod.PeriodEnd)
        {
            return new SubscriptionStatusSnapshot(
                SubscriptionStatus.Inactive,
                AccessLevel.PaymentOnly,
                DaysRemaining: null,
                IsTrial: true,
                CurrentPeriod: currentPeriod
            );
        }

        // When a tenant has explicitly chosen to cancel, skip the Overdue/Suspended warning cycle.
        // "Cancel at period end" means the subscription ends cleanly when the paid period expires.
        // IsTrial is always false here — the trial-expired case is handled by the earlier check above.
        // ApplyStatusFilter mirrors this by excluding CancelAtPeriodEnd tenants from Overdue/Suspended.
        if (CancelAtPeriodEnd && date > currentPeriod.PeriodEnd)
        {
            return new SubscriptionStatusSnapshot(
                SubscriptionStatus.Inactive,
                AccessLevel.PaymentOnly,
                DaysRemaining: null,
                IsTrial: false,
                CurrentPeriod: currentPeriod
            );
        }

        var status = date switch
        {
            _ when date <= currentPeriod.PeriodEnd => SubscriptionStatus.Active,
            _ when date <= currentPeriod.GracePeriodEnd => SubscriptionStatus.Overdue,
            _ when date <= currentPeriod.GracePeriodEnd.AddDays(suspensionBufferDays) => SubscriptionStatus.Suspended,
            _ => SubscriptionStatus.Inactive,
        };

        var accessLevel = status switch
        {
            SubscriptionStatus.Active or SubscriptionStatus.Overdue => AccessLevel.Full,
            SubscriptionStatus.Suspended => AccessLevel.ReadOnly,
            _ => AccessLevel.PaymentOnly,
        };

        // Calculate days remaining based on status
        int? daysRemaining = status switch
        {
            SubscriptionStatus.Active => currentPeriod.PeriodEnd.DayNumber - date.DayNumber,
            SubscriptionStatus.Overdue => currentPeriod.GracePeriodEnd.DayNumber - date.DayNumber,
            SubscriptionStatus.Suspended => currentPeriod.GracePeriodEnd.AddDays(suspensionBufferDays).DayNumber
                - date.DayNumber,
            _ => null,
        };

        return new SubscriptionStatusSnapshot(status, accessLevel, daysRemaining, currentPeriod.IsTrial, currentPeriod);
    }

    /// <summary>
    /// Gets the current active period based on the reference date.
    /// A period is considered current if the reference date falls within:
    /// PeriodStart &lt;= date &lt;= GracePeriodEnd + suspensionBufferDays
    /// </summary>
    /// <param name="suspensionBufferDays">Number of days after grace period before subscription becomes inactive (default: 30).</param>
    /// <param name="referenceDate">The date to check (defaults to today).</param>
    /// <returns>The current active period, or null if no period matches the criteria.</returns>
    private SubscriptionPeriod? GetCurrentPeriod(int suspensionBufferDays, DateOnly referenceDate)
    {
        return _periods
            .Where(p =>
                referenceDate >= p.PeriodStart && referenceDate <= p.GracePeriodEnd.AddDays(suspensionBufferDays)
            )
            .OrderByDescending(p => p.PeriodStart)
            .FirstOrDefault();
    }

    /// <summary>
    /// Gets the latest valid period (paid or trial) for calculating expiry dates.
    /// Used for determining "paid until" date and days until expiry.
    /// </summary>
    /// <returns>The latest period ordered by PeriodEnd (paid or trial), or null if none exist.</returns>
    public SubscriptionPeriod? GetLatestValidPeriod()
    {
        // Include trial periods (IsTrial=true) as they provide valid coverage
        return _periods
            .Where(p => p.Payments.Count > 0 || p.IsTrial)
            .OrderByDescending(p => p.PeriodEnd)
            .FirstOrDefault();
    }

    /// <summary>
    /// Creates a new billing period for a payment with fair billing logic.
    /// Determines period start date based on subscription history and gaps.
    /// </summary>
    /// <param name="amount">Payment amount</param>
    /// <param name="periodCount">Number of periods (1=1 month/year, 3=3 months, 12=yearly)</param>
    /// <param name="gracePeriodDays">Grace period days from options</param>
    /// <param name="today">Reference date for calculations</param>
    /// <returns>New subscription period ready to be linked to payment</returns>
    public SubscriptionPeriod CreatePeriodForPayment(
        decimal amount,
        int periodCount,
        int gracePeriodDays,
        DateOnly today
    )
    {
        // Fair billing: Determine start date based on subscription history
        var lastPaidPeriod = GetLatestValidPeriod();

        DateOnly periodStart;

        if (lastPaidPeriod is null)
        {
            // No previous payment -> Fresh start from today
            periodStart = today;
        }
        else
        {
            // Check gap duration from last paid period's grace end
            var daysSinceGraceEnd = today.DayNumber - lastPaidPeriod.GracePeriodEnd.DayNumber;

            if (daysSinceGraceEnd <= 0)
            {
                // Still within grace -> CONTINUITY (charge grace days)
                periodStart = lastPaidPeriod.PeriodEnd.AddDays(1);
            }
            else
            {
                // Beyond grace -> FRESH START (gap forgiven)
                periodStart = today;
            }
        }

        // Calculate period end based on billing cycle and period count
        var cycleMonths = BillingCycle == BillingCycle.Monthly ? 1 : 12;
        var totalMonths = cycleMonths * periodCount;
        var periodEnd = periodStart.AddMonths(totalMonths).AddDays(-1);
        var gracePeriodEnd = periodEnd.AddDays(gracePeriodDays);

        return new SubscriptionPeriod
        {
            Subscription = this,
            PeriodStart = periodStart,
            PeriodEnd = periodEnd,
            GracePeriodEnd = gracePeriodEnd,
            Amount = amount,
            PlanSnapshot = Plan,
            IsTrial = false,
        };
    }

    /// <summary>
    /// Adds a new billing period to this subscription.
    /// </summary>
    public void AddPeriod(SubscriptionPeriod period)
    {
        _periods.Add(period);
    }
}
