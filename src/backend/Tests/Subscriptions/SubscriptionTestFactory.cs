using KuyumSmart.Domain.Payments;
using KuyumSmart.Domain.SubscriptionPeriods;
using KuyumSmart.Domain.Subscriptions;

namespace KuyumSmart.Tests.Subscriptions;

/// <summary>
/// Builders for <see cref="Subscription"/> aggregates used across the subscription domain tests.
/// Everything is date-deterministic (fixed <see cref="Start"/>) so the status/billing assertions
/// never depend on the wall clock.
/// </summary>
internal static class SubscriptionTestFactory
{
    public const int GraceDays = 7;
    public const int SuspensionDays = 30;

    /// <summary>Fixed subscription start date used as the anchor for every fixture.</summary>
    public static readonly DateOnly Start = new(2026, 1, 1);

    public static SubscriptionPlan Plan(
        TenantModules modules = TenantModules.Core,
        decimal pricePerSeat = 10m,
        int? productLimit = 100
    ) => SubscriptionPlan.Create("Test Plan", modules, pricePerSeat, productLimit);

    /// <summary>
    /// A monthly subscription with a single PAID period. The period runs from <paramref name="today"/>
    /// (default <see cref="Start"/>) for one month; a <see cref="Payment"/> is attached so the status
    /// logic treats the period as paid.
    /// </summary>
    public static Subscription PaidMonthly(
        out SubscriptionPeriod period,
        DateOnly? today = null,
        int seats = 1,
        decimal amount = 10m,
        SubscriptionPlan? plan = null
    )
    {
        var sub = Subscription.Create(1, plan ?? Plan(), BillingCycle.Monthly, Start, seats);
        period = sub.CreatePeriodForPayment(amount, periodCount: 1, GraceDays, today ?? Start);
        period.Payments.Add(new Payment { Amount = amount });
        return sub;
    }
}
