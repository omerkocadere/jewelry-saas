using FluentValidation;
using KuyumSmart.Application.Invoicing.Common;
using KuyumSmart.Application.Invoicing.UpdateSettings;
using KuyumSmart.Application.Sales.Invoicing.IssueSaleInvoice;
using KuyumSmart.Domain.Invoicing;
using KuyumSmart.Tests.TestSupport;

namespace KuyumSmart.Tests.Invoicing;

/// <summary>
/// Pins what a workmanship share has to be — and that a share nobody gave is not judged at all.
/// </summary>
/// <remarks>
/// The shop's settings and a fiş's invoice dialog ask one rule (<see cref="LaborShareRules"/>), with no guard around it
/// for the share left empty: a shop may set none, and a dialog may leave it to the shop's own. That rests on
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
    [InlineData("99.99")]
    public void AShareAboveNoughtAndBelowAHundred_ToTheHundredth_Passes(string share)
    {
        Assert.True(IsValid(decimal.Parse(share, System.Globalization.CultureInfo.InvariantCulture)));
    }

    [Theory]
    [InlineData("0")] // no workmanship to charge VAT on
    [InlineData("100")] // no metal
    [InlineData("-5")]
    [InlineData("100.5")]
    [InlineData("12.345")] // finer than it is stored
    public void AnyOtherShare_IsRefused(string share)
    {
        Assert.False(IsValid(decimal.Parse(share, System.Globalization.CultureInfo.InvariantCulture)));
    }

    [Fact]
    public void TheShopsSettings_MayLeaveTheShareUnset_AndRefuseOneOutOfRange()
    {
        var validator = new UpdateInvoicingSettingsCommandValidator(new FakeLocalizer());

        Assert.DoesNotContain(validator.Validate(Settings(share: null)).Errors, IsAboutTheShare);
        Assert.Contains(validator.Validate(Settings(share: 100m)).Errors, IsAboutTheShare);
    }

    [Fact]
    public void AFisInvoice_MayLeaveTheShareToTheShops_AndRefuseOneOutOfRange()
    {
        var validator = new IssueSaleInvoiceCommandValidator(new FakeLocalizer());

        Assert.DoesNotContain(validator.Validate(Issue(share: null)).Errors, IsAboutTheShare);
        Assert.Contains(validator.Validate(Issue(share: 0m)).Errors, IsAboutTheShare);
    }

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
