using FluentValidation;
using KuyumSmart.Application.Invoicing.Common;
using KuyumSmart.Application.Invoicing.UpdateSettings;
using KuyumSmart.Application.Marketplace.Invoicing.IssueOrderInvoice;
using KuyumSmart.Application.Marketplace.Invoicing.PreviewOrderInvoice;
using KuyumSmart.Application.Sales.Invoicing.IssueSaleInvoice;
using KuyumSmart.Application.Sales.Invoicing.PreviewSaleInvoice;
using KuyumSmart.Domain.Invoicing;
using KuyumSmart.Tests.TestSupport;

namespace KuyumSmart.Tests.Invoicing;

/// <summary>
/// Pins what a workmanship share has to be — and that a share nobody gave is not judged at all.
/// </summary>
/// <remarks>
/// The tenant's settings and a fiş's invoice dialog ask one rule (<see cref="LaborShareRules"/>), with no guard around
/// it for the share left empty: a tenant may set none, and a dialog may leave it to the tenant's own. That rests on
/// FluentValidation letting a null through both validators, which nothing in their signatures says — so it is asked of
/// the library the build actually runs on, here.
/// </remarks>
public class LaborShareRuleTests
{
    private sealed record Typed(decimal? Share);

    private sealed class TypedValidator : AbstractValidator<Typed>
    {
        public TypedValidator() => RuleFor(x => x.Share).LaborShare(new FakeLocalizer());
    }

    private static bool IsValid(decimal? share) => new TypedValidator().Validate(new Typed(share)).IsValid;

    [Fact]
    public void AShareNobodyGave_IsNotJudged()
    {
        Assert.True(IsValid(null));
    }

    [Theory]
    [InlineData("0.01")]
    [InlineData("12.34")]
    [InlineData("20")]
    [InlineData("20.50")] // a trailing zero is not a third decimal
    [InlineData("30")] // the ceiling itself is a share
    [InlineData("30.00")]
    public void AShareAboveNoughtAndNoMoreThanTheCeiling_ToTheHundredth_Passes(string share)
    {
        Assert.True(IsValid(decimal.Parse(share, System.Globalization.CultureInfo.InvariantCulture)));
    }

    [Theory]
    [InlineData("0")] // no workmanship to charge VAT on
    [InlineData("30.01")] // the ceiling, and a hundredth over it
    [InlineData("35")] // a typo that is VAT out of the tenant's pocket on every sale
    [InlineData("99.99")]
    [InlineData("100")]
    [InlineData("-5")]
    [InlineData("100.5")]
    [InlineData("12.345")] // finer than it is stored
    public void AnyOtherShare_IsRefused(string share)
    {
        Assert.False(IsValid(decimal.Parse(share, System.Globalization.CultureInfo.InvariantCulture)));
    }

    [Fact]
    public void TheCeiling_IsThirtyPercent_AndFiftyForAnOrderInvoicedByHand()
    {
        Assert.Equal(30m, LaborShareRules.MaxPercent);
        Assert.Equal(50m, LaborShareRules.OrderMaxPercent);
    }

    [Fact]
    public void TheTenantsSettings_MayLeaveTheShareUnset_AndRefuseOneOutOfRange()
    {
        var validator = new UpdateInvoicingSettingsCommandValidator(new FakeLocalizer());

        Assert.DoesNotContain(validator.Validate(Settings(share: null)).Errors, IsAboutTheShare);
        Assert.DoesNotContain(validator.Validate(Settings(share: 30m)).Errors, IsAboutTheShare);
        Assert.Contains(validator.Validate(Settings(share: 31m)).Errors, IsAboutTheShare);
    }

    [Fact]
    public void AFisInvoice_MayLeaveTheShareToTheTenants_AndRefuseOneOutOfRange()
    {
        var validator = new IssueSaleInvoiceCommandValidator(new FakeLocalizer());

        Assert.DoesNotContain(validator.Validate(Issue(share: null)).Errors, IsAboutTheShare);
        Assert.DoesNotContain(validator.Validate(Issue(share: 30m)).Errors, IsAboutTheShare);
        Assert.Contains(validator.Validate(Issue(share: 0m)).Errors, IsAboutTheShare);
        Assert.Contains(validator.Validate(Issue(share: 31m)).Errors, IsAboutTheShare);
    }

    [Fact]
    public void AFisInvoicePreview_RefusesTheSameShare()
    {
        var validator = new PreviewSaleInvoiceQueryValidator(new FakeLocalizer());

        Assert.DoesNotContain(validator.Validate(new PreviewSaleInvoiceQuery(1, null, null)).Errors, IsAboutTheShare);
        Assert.DoesNotContain(validator.Validate(new PreviewSaleInvoiceQuery(1, 30m, null)).Errors, IsAboutTheShare);
        Assert.Contains(validator.Validate(new PreviewSaleInvoiceQuery(1, 31m, null)).Errors, IsAboutTheShare);
    }

    [Fact]
    public void AnOnlineOrdersInvoice_TakesNoughtToFifty()
    {
        var issue = new IssueOrderInvoiceCommandValidator(new FakeLocalizer());
        var preview = new PreviewOrderInvoiceQueryValidator(new FakeLocalizer());

        foreach (var share in new decimal?[] { null, 0m, 0.01m, 30m, 35m, 50m })
        {
            Assert.DoesNotContain(issue.Validate(Order(share)).Errors, IsAboutTheShare);
            Assert.DoesNotContain(preview.Validate(new PreviewOrderInvoiceQuery("o-1", share)).Errors, IsAboutTheShare);
        }

        foreach (var share in new[] { -0.01m, 50.01m, 12.345m })
        {
            Assert.Contains(issue.Validate(Order(share)).Errors, IsAboutTheShare);
            Assert.Contains(preview.Validate(new PreviewOrderInvoiceQuery("o-1", share)).Errors, IsAboutTheShare);
        }
    }

    private static IssueOrderInvoiceCommand Order(decimal? share) => new("o-1", InvoicingMode.Simulation, share);

    private static bool IsAboutTheShare(FluentValidation.Results.ValidationFailure failure) =>
        failure.PropertyName == nameof(UpdateInvoicingSettingsCommand.LaborSharePercent);

    private static UpdateInvoicingSettingsCommand Settings(decimal? share) =>
        new(
            share,
            OnlineItemName: string.Empty,
            new InvoiceSellerDto(
                "Parlak Kuyumculuk",
                "1234567890",
                "Fatih",
                "Kapalıçarşı 12",
                "Fatih",
                "İstanbul",
                null,
                null,
                null
            ),
            new InvoiceCarrierDto(null, null)
        );

    private static IssueSaleInvoiceCommand Issue(decimal? share) =>
        new(Id: 1, InvoicingMode.Simulation, share, VatPercent: null);
}
