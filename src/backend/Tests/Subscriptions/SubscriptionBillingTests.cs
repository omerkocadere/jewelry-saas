using KuyumSmart.Domain.Subscriptions;
using static KuyumSmart.Tests.Subscriptions.SubscriptionTestFactory;

namespace KuyumSmart.Tests.Subscriptions;

/// <summary>
/// Covers the "fair billing" period math in <see cref="Subscription.CreatePeriodForPayment"/>. These are the
/// rules a mis-edit would silently turn into double or missing service windows.
/// </summary>
public class SubscriptionBillingTests
{
    [Fact]
    public void CreatePeriod_FirstPayment_StartsToday()
    {
        var sub = Subscription.Create(1, Plan(), BillingCycle.Monthly, Start, 1);

        var period = sub.CreatePeriodForPayment(10m, 1, GraceDays, new DateOnly(2026, 3, 10));

        Assert.Equal(new DateOnly(2026, 3, 10), period.PeriodStart);
        Assert.Equal(new DateOnly(2026, 4, 9), period.PeriodEnd); // +1 month, inclusive (−1 day)
    }

    [Fact]
    public void CreatePeriod_RenewalWithinGrace_ContinuesFromPreviousEndWithNoGap()
    {
        var sub = PaidMonthly(out _); // 2026-01-01 → 01-31, grace to 02-07

        // Pay again while still inside the grace window → seamless continuation.
        var second = sub.CreatePeriodForPayment(10m, 1, GraceDays, new DateOnly(2026, 2, 5));

        Assert.Equal(new DateOnly(2026, 2, 1), second.PeriodStart); // previous PeriodEnd + 1 day
    }

    [Fact]
    public void CreatePeriod_RenewalBeyondGrace_StartsFreshAndForgivesTheGap()
    {
        var sub = PaidMonthly(out _); // grace ends 2026-02-07

        var second = sub.CreatePeriodForPayment(10m, 1, GraceDays, new DateOnly(2026, 3, 1));

        Assert.Equal(new DateOnly(2026, 3, 1), second.PeriodStart); // fresh start today, no back-billing
    }

    [Fact]
    public void GetNextPeriodStart_MatchesCreatePeriod_AndFlagsFreshStart()
    {
        // No history → fresh start today.
        var fresh = Subscription.Create(1, Plan(), BillingCycle.Monthly, Start, 1);
        var firstStart = fresh.GetNextPeriodStart(new DateOnly(2026, 3, 10));
        Assert.Equal(new DateOnly(2026, 3, 10), firstStart.Date);
        Assert.True(firstStart.IsFreshStart);

        // Within grace → seamless continuation from previous PeriodEnd + 1, not a fresh start.
        var paid = PaidMonthly(out _); // 2026-01-01 → 01-31, grace to 02-07
        var withinGrace = paid.GetNextPeriodStart(new DateOnly(2026, 2, 5));
        Assert.Equal(new DateOnly(2026, 2, 1), withinGrace.Date);
        Assert.False(withinGrace.IsFreshStart);

        // Beyond grace → fresh start today, gap forgiven.
        var beyondGrace = PaidMonthly(out _).GetNextPeriodStart(new DateOnly(2026, 3, 1));
        Assert.Equal(new DateOnly(2026, 3, 1), beyondGrace.Date);
        Assert.True(beyondGrace.IsFreshStart);

        // Boundary: today == GracePeriodEnd (02-07) is still within grace → continuity, not fresh.
        var onGraceEnd = PaidMonthly(out _).GetNextPeriodStart(new DateOnly(2026, 2, 7));
        Assert.Equal(new DateOnly(2026, 2, 1), onGraceEnd.Date);
        Assert.False(onGraceEnd.IsFreshStart);
    }

    /// <summary>
    /// A trial carries a GracePeriodEnd but no grace: it is Inactive the day after it ends. A tenant that
    /// converts five days later starts paying that day, not from the end of the trial — it would otherwise
    /// pay for the five days it was locked out.
    /// </summary>
    [Fact]
    public void CreatePeriod_ConvertingAfterTheTrialEnded_StartsFresh()
    {
        // 30-day trial: 2026-01-01 → 01-30, a GracePeriodEnd of 02-06 it never grants.
        var sub = Subscription.StartTrial(1, Plan(), BillingCycle.Monthly, Start, trialDays: 30, GraceDays);
        var payday = new DateOnly(2026, 2, 4);

        Assert.Equal(SubscriptionStatus.Inactive, sub.GetStatusSnapshot(SuspensionDays, payday).Status);

        var paid = sub.CreatePeriodForPayment(10m, 1, GraceDays, payday);

        Assert.Equal(payday, paid.PeriodStart);
    }

    /// <summary>Converting on the trial's last day, while it still serves, keeps the cycle: no gap, no overlap.</summary>
    [Fact]
    public void CreatePeriod_ConvertingOnTheTrialsLastDay_ContinuesFromIt()
    {
        var sub = Subscription.StartTrial(1, Plan(), BillingCycle.Monthly, Start, trialDays: 30, GraceDays);

        var paid = sub.CreatePeriodForPayment(10m, 1, GraceDays, new DateOnly(2026, 1, 30));

        Assert.Equal(new DateOnly(2026, 1, 31), paid.PeriodStart);
    }

    /// <summary>
    /// A subscription cancelled at period end gets no grace either: renewed inside what would have been
    /// its grace window, it starts the day it is paid. The flag is read before the payment resets it.
    /// </summary>
    [Fact]
    public void CreatePeriod_RenewingACancelledSubscriptionAfterItsEnd_StartsFresh()
    {
        var sub = PaidMonthly(out _); // 2026-01-01 → 01-31, grace to 02-07
        sub.Cancel("closing for winter");
        var payday = new DateOnly(2026, 2, 5);

        Assert.Equal(SubscriptionStatus.Inactive, sub.GetStatusSnapshot(SuspensionDays, payday).Status);

        var renewed = sub.CreatePeriodForPayment(10m, 1, GraceDays, payday);

        Assert.Equal(payday, renewed.PeriodStart);
        Assert.False(sub.CancelAtPeriodEnd);
    }

    [Fact]
    public void CreatePeriod_ResetsScheduledCancellation()
    {
        var sub = PaidMonthly(out _);
        sub.Cancel("changed mind");

        _ = sub.CreatePeriodForPayment(10m, 1, GraceDays, new DateOnly(2026, 2, 5));

        Assert.False(sub.CancelAtPeriodEnd);
    }
}
