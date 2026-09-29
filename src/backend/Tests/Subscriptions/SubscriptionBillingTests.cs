using KuyumSmart.Application.Common.Options;
using KuyumSmart.Domain.Subscriptions;
using static KuyumSmart.Tests.Subscriptions.SubscriptionTestFactory;

namespace KuyumSmart.Tests.Subscriptions;

/// <summary>
/// Covers the "fair billing" period math in <see cref="Subscription.CreatePeriodForPayment"/>
/// and the renewal-amount computation. These are the rules a mis-edit would silently turn into
/// double or missing service windows.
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

    [Fact]
    public void CreatePeriod_ResetsScheduledCancellation()
    {
        var sub = PaidMonthly(out _);
        sub.Cancel("changed mind");

        _ = sub.CreatePeriodForPayment(10m, 1, GraceDays, new DateOnly(2026, 2, 5));

        Assert.False(sub.CancelAtPeriodEnd);
    }

    [Fact]
    public void ComputeRenewalAmount_Monthly_IsSeatsTimesPriceTimesPeriods()
    {
        var sub = Subscription.Create(1, Plan(pricePerSeat: 10m), BillingCycle.Monthly, Start, seatCount: 2);

        Assert.Equal(20m, sub.ComputeRenewalAmount(periodCount: 1, yearlyDiscountPercentage: 0m));
        Assert.Equal(60m, sub.ComputeRenewalAmount(periodCount: 3, yearlyDiscountPercentage: 0m));
    }

    [Fact]
    public void ComputeRenewalAmount_Yearly_AppliesYearlyDiscount()
    {
        var sub = Subscription.Create(1, Plan(pricePerSeat: 10m), BillingCycle.Yearly, Start, seatCount: 1);

        // 10/seat × 12 months × 1 period = 120, then −20% = 96.
        Assert.Equal(96m, sub.ComputeRenewalAmount(periodCount: 1, yearlyDiscountPercentage: 20m));
    }

    /// <summary>
    /// The payment form multiplies the server's per-period price by the period count, so a
    /// multi-period renewal must cost exactly that — each period rounded on its own, never the sum.
    /// </summary>
    [Fact]
    public void ComputeRenewalAmount_IsPeriodAmountTimesPeriodCount()
    {
        // 33.33 × 12 × (1 − 1/12) = 366.63 per year; three years is 3 × 366.63, not round(1099.89).
        var sub = Subscription.Create(1, Plan(pricePerSeat: 33.33m), BillingCycle.Yearly, Start, seatCount: 1);
        var perPeriod = sub.ComputePeriodAmount(100m / 12m);

        Assert.Equal(366.63m, perPeriod);
        Assert.Equal(perPeriod * 3, sub.ComputeRenewalAmount(periodCount: 3, yearlyDiscountPercentage: 100m / 12m));
    }

    /// <summary>
    /// The published offer is "one month of twelve free": a $100/month store pays $1,100 a year.
    /// Both the code default and the (truncated) appsettings value must land on exactly that.
    /// </summary>
    [Theory]
    [InlineData(1, 1100)]
    [InlineData(3, 3300)]
    public void ComputeRenewalAmount_Yearly_OneMonthFree_ChargesElevenMonths(int stores, int expected)
    {
        var sub = Subscription.Create(1, Plan(pricePerSeat: 100m), BillingCycle.Yearly, Start, seatCount: stores);

        Assert.Equal((decimal)expected, sub.ComputeRenewalAmount(periodCount: 1, yearlyDiscountPercentage: new SubscriptionOptions
        {
            GracePeriodDays = 7,
            SuspensionPeriodDays = 30,
            DefaultTrialDays = 30,
        }.YearlyDiscountPercentage));
        Assert.Equal((decimal)expected, sub.ComputeRenewalAmount(periodCount: 1, yearlyDiscountPercentage: 8.33333333333333m));
    }

    [Fact]
    public void MonthlyNet_FloorsAtZeroWhenFlatDiscountExceedsGross()
    {
        var sub = Subscription.Create(
            1,
            Plan(pricePerSeat: 10m),
            BillingCycle.Monthly,
            Start,
            seatCount: 1,
            monthlyDiscount: 15m
        );

        Assert.Equal(0m, sub.GetMonthlyNetAmount());
    }
}
