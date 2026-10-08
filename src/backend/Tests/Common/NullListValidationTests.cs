using FluentValidation.TestHelper;
using KuyumSmart.Application.CardCommissions.SaveCardCommissions;
using KuyumSmart.Application.Counterparties.Crm.SetMeasurements;
using KuyumSmart.Application.Counterparties.Crm.SetSpecialDates;
using KuyumSmart.Application.PriceScreens.Common;
using KuyumSmart.Application.PriceScreens.Update;
using KuyumSmart.Application.Transfers.Create;
using KuyumSmart.Application.Valuables.Common;
using KuyumSmart.Domain.PriceScreens;
using KuyumSmart.Tests.TestSupport;

namespace KuyumSmart.Tests.Common;

/// <summary>
/// A list sent as <c>null</c> is a 400 the caller can read, never a 500.
/// </summary>
/// <remarks>
/// System.Text.Json binds <c>null</c> into a non-nullable list, and FluentValidation runs a rule's whole
/// chain unless told to stop — so a <c>Must</c> behind <c>NotNull</c> counts a null list and throws. Each
/// case here is a chain that once did.
/// </remarks>
public class NullListValidationTests
{
    [Fact]
    public async Task APriceScreenEdit_WithNoItemList_IsRefused()
    {
        var validator = new UpdatePriceScreenCommandValidator(
            new FakeLocalizer(),
            new PriceScreenCatalog(new PriceBoardCatalog(StubGoldCoinCatalog.Empty))
        );

        var result = await validator.TestValidateAsync(
            new UpdatePriceScreenCommand(1, "Vitrin", 1, PriceScreenTheme.Dark, null, null!)
        );

        result.ShouldHaveValidationErrorFor(x => x.VisibleAssets);
    }

    [Fact]
    public async Task SpecialDates_WithNoList_AreRefused()
    {
        var result = await new SetSpecialDatesCommandValidator(new FakeLocalizer()).TestValidateAsync(
            new SetSpecialDatesCommand(1, null!)
        );

        result.ShouldHaveValidationErrorFor(x => x.Dates);
    }

    [Fact]
    public async Task Measurements_WithNoList_AreRefused()
    {
        var result = await new SetMeasurementsCommandValidator(new FakeLocalizer()).TestValidateAsync(
            new SetMeasurementsCommand(1, null!)
        );

        result.ShouldHaveValidationErrorFor(x => x.Measurements);
    }

    [Fact]
    public async Task CardCommissions_WithNoSheets_AreRefused()
    {
        var result = await new SaveCardCommissionsCommandValidator(new FakeLocalizer()).TestValidateAsync(
            new SaveCardCommissionsCommand(null!)
        );

        result.ShouldHaveValidationErrorFor(x => x.Sheets);
    }

    [Fact]
    public async Task ACardCommissionSheet_WithNoRows_IsRefused()
    {
        var result = await new SaveCardCommissionsCommandValidator(new FakeLocalizer()).TestValidateAsync(
            new SaveCardCommissionsCommand([new CardCommissionSheetInput(1, null!)])
        );

        result.ShouldHaveValidationErrorFor("Sheets[0].Rows");
    }

    [Fact]
    public async Task ATransfer_WithNoProducts_IsRefused()
    {
        var result = await new CreateTransferRequestCommandValidator().TestValidateAsync(
            new CreateTransferRequestCommand(1, null!, null)
        );

        result.ShouldHaveValidationErrorFor(x => x.ProductIds);
    }

    /// <summary>Stopping at the first failure still reports the rules behind it once the list is there.</summary>
    [Fact]
    public async Task APriceScreenEdit_WithTooManyItems_IsStillRefused()
    {
        var validator = new UpdatePriceScreenCommandValidator(
            new FakeLocalizer(),
            new PriceScreenCatalog(new PriceBoardCatalog(StubGoldCoinCatalog.Empty))
        );

        var result = await validator.TestValidateAsync(
            new UpdatePriceScreenCommand(1, "Vitrin", 1, PriceScreenTheme.Dark, null, [.. Enumerable.Repeat("GOLD:24", 61)])
        );

        result.ShouldHaveValidationErrorFor(x => x.VisibleAssets);
    }
}
