using KuyumSmart.Domain.Subscriptions;
using static KuyumSmart.Tests.Subscriptions.SubscriptionTestFactory;

namespace KuyumSmart.Tests.Subscriptions;

/// <summary>
/// Covers <see cref="Subscription.GetStatusSnapshot"/> — the single source of truth for
/// Active / Overdue / Suspended / Inactive and the derived access level. A paid monthly period
/// here runs 2026-01-01 → 2026-01-31, grace to 2026-02-07, suspension to 2026-03-09.
/// </summary>
public class SubscriptionStatusTests
{
    [Fact]
    public void PaidPeriod_WithinPeriod_IsActiveWithFullAccessAndCorrectDaysRemaining()
    {
        var sub = PaidMonthly(out _);

        var snap = sub.GetStatusSnapshot(SuspensionDays, new DateOnly(2026, 1, 15));

        Assert.Equal(SubscriptionStatus.Active, snap.Status);
        Assert.Equal(AccessLevel.Full, snap.AccessLevel);
        Assert.Equal(16, snap.DaysRemaining); // 31 - 15
    }

    [Fact]
    public void PaidPeriod_OnExactPeriodEnd_IsStillActive()
    {
        var sub = PaidMonthly(out _);

        var snap = sub.GetStatusSnapshot(SuspensionDays, new DateOnly(2026, 1, 31));

        Assert.Equal(SubscriptionStatus.Active, snap.Status);
    }

    [Fact]
    public void PaidPeriod_WithinGraceWindow_IsOverdueButKeepsFullAccess()
    {
        var sub = PaidMonthly(out _);

        var snap = sub.GetStatusSnapshot(SuspensionDays, new DateOnly(2026, 2, 1));

        Assert.Equal(SubscriptionStatus.Overdue, snap.Status);
        Assert.Equal(AccessLevel.Full, snap.AccessLevel);
    }

    [Fact]
    public void PaidPeriod_AfterGraceWithinSuspension_IsSuspendedReadOnly()
    {
        var sub = PaidMonthly(out _);

        var snap = sub.GetStatusSnapshot(SuspensionDays, new DateOnly(2026, 2, 20));

        Assert.Equal(SubscriptionStatus.Suspended, snap.Status);
        Assert.Equal(AccessLevel.ReadOnly, snap.AccessLevel);
    }

    [Fact]
    public void PaidPeriod_AfterSuspension_IsInactivePaymentOnly()
    {
        var sub = PaidMonthly(out _);

        var snap = sub.GetStatusSnapshot(SuspensionDays, new DateOnly(2026, 3, 15));

        Assert.Equal(SubscriptionStatus.Inactive, snap.Status);
        Assert.Equal(AccessLevel.PaymentOnly, snap.AccessLevel);
        Assert.Null(snap.DaysRemaining);
    }

    [Fact]
    public void NonTrialPeriod_WithoutPayment_IsInactive()
    {
        var sub = Subscription.Create(1, Plan(), BillingCycle.Monthly, Start, 1);
        _ = sub.CreatePeriodForPayment(10m, 1, GraceDays, Start); // never paid

        var snap = sub.GetStatusSnapshot(SuspensionDays, new DateOnly(2026, 1, 15));

        Assert.Equal(SubscriptionStatus.Inactive, snap.Status);
    }

    [Fact]
    public void ZeroAmountPeriod_WithoutPayment_IsExemptAndActive()
    {
        // Free/promo periods (Amount == 0) never require a payment.
        var sub = Subscription.Create(1, Plan(), BillingCycle.Monthly, Start, 1);
        _ = sub.CreatePeriodForPayment(0m, 1, GraceDays, Start);

        var snap = sub.GetStatusSnapshot(SuspensionDays, new DateOnly(2026, 1, 15));

        Assert.Equal(SubscriptionStatus.Active, snap.Status);
    }

    [Fact]
    public void Trial_WithinTrial_IsActiveAndFlaggedAsTrial()
    {
        var sub = Subscription.StartTrial(1, Plan(), BillingCycle.Monthly, Start, trialDays: 14, GraceDays);

        var snap = sub.GetStatusSnapshot(SuspensionDays, new DateOnly(2026, 1, 10));

        Assert.Equal(SubscriptionStatus.Active, snap.Status);
        Assert.True(snap.IsTrial);
    }

    [Fact]
    public void Trial_AfterEnd_IsInactiveWithNoGraceWindow()
    {
        // Trial period ends 2026-01-14; trials expire immediately with no grace.
        var sub = Subscription.StartTrial(1, Plan(), BillingCycle.Monthly, Start, trialDays: 14, GraceDays);

        var snap = sub.GetStatusSnapshot(SuspensionDays, new DateOnly(2026, 1, 15));

        Assert.Equal(SubscriptionStatus.Inactive, snap.Status);
    }

    [Fact]
    public void CancelAtPeriodEnd_PastPeriodEnd_SkipsGraceAndGoesInactive()
    {
        var sub = PaidMonthly(out _);
        sub.Cancel("customer left"); // must run AFTER the period exists — a payment resets the flag

        // A normal sub would be Overdue here (within grace); a cancel-scheduled one is Inactive.
        var snap = sub.GetStatusSnapshot(SuspensionDays, new DateOnly(2026, 2, 1));

        Assert.Equal(SubscriptionStatus.Inactive, snap.Status);
    }

    [Fact]
    public void NoPeriodsAtAll_IsInactive()
    {
        var sub = Subscription.Create(1, Plan(), BillingCycle.Monthly, Start, 1);

        var snap = sub.GetStatusSnapshot(SuspensionDays, new DateOnly(2026, 1, 15));

        Assert.Equal(SubscriptionStatus.Inactive, snap.Status);
    }
}
