using FluentValidation.TestHelper;
using KuyumSmart.Application.Subscriptions.RecordPayment;
using KuyumSmart.Domain.Payments;
using KuyumSmart.Tests.TestSupport;

namespace KuyumSmart.Tests.Subscriptions;

/// <summary>
/// Every tenant is on a price of its own, so what a period costs is said by the platform's admin as the period is
/// opened — nothing computes it. A tenant that pays nothing is a period at 0, which has to be said too: an amount
/// left out is not a free period.
/// </summary>
public class PaymentAmountRuleTests
{
    private static readonly RecordPaymentCommandValidator Payment = new(new FakeLocalizer());

    private static RecordPaymentCommand Months(decimal? amount, bool supplementary = false) =>
        new(TenantId: 7, PeriodCount: 12, supplementary, PaymentMethod.Manual, amount);

    [Theory]
    [InlineData(0)]
    [InlineData(300)]
    public void APeriodIsOpenedAtTheAmountSaid_NothingIncluded(int amount) =>
        Payment.TestValidate(Months(amount)).ShouldNotHaveAnyValidationErrors();

    [Fact]
    public void APeriodWithNoAmountSaid_IsRefused() =>
        Payment.TestValidate(Months(null)).ShouldHaveValidationErrorFor(x => x.Amount);

    [Fact]
    public void APeriodIsNeverOpenedAtLessThanNothing() =>
        Payment.TestValidate(Months(-1m)).ShouldHaveValidationErrorFor(x => x.Amount);

    /// <summary>A supplementary payment is money added to a period already open: nothing is not a payment.</summary>
    [Fact]
    public void ASupplementaryPayment_IsMoreThanNothing()
    {
        Payment.TestValidate(Months(0m, supplementary: true)).ShouldHaveValidationErrorFor(x => x.Amount);
        Payment.TestValidate(Months(null, supplementary: true)).ShouldHaveValidationErrorFor(x => x.Amount);
        Payment.TestValidate(Months(40m, supplementary: true)).ShouldNotHaveAnyValidationErrors();
    }
}
