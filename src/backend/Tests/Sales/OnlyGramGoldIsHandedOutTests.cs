using FluentValidation.TestHelper;
using KuyumSmart.Application.Sales.Common;
using KuyumSmart.Application.Sales.CompleteSale;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Sales;
using KuyumSmart.Domain.Valuables;
using KuyumSmart.Tests.TestSupport;

namespace KuyumSmart.Tests.Sales;

/// <summary>
/// Gold is taken in at any karat and handed out at one: gram altın, the 24K row.
/// </summary>
/// <remarks>
/// A 22 ayar or 14 ayar line on the giving side of a fiş would sell gold by the gram at a karat nobody
/// sells it at — those leave the shop as finished pieces, which are barcoded stock. The refusal sits on
/// the line's own purity field, so the message points at the box the seller chose it in.
/// </remarks>
public class OnlyGramGoldIsHandedOutTests
{
    private static CompleteSaleDocumentCommand Fis(ValuableKind kind, Karat purity) =>
        new(
            VaultId: 1,
            CounterpartyId: null,
            Currency: DisplayCurrency.TRY,
            CurrentAccountUnit: null,
            OccurredAt: null,
            Notes: null,
            Items: [new SaleItemInput(null, kind, null, purity, null, 1m, PriceBasis.PerUnit, 5_000m, null)],
            Tenders: [],
            RateLockId: Guid.NewGuid()
        );

    private static Task<FluentValidation.TestHelper.TestValidationResult<CompleteSaleDocumentCommand>> ValidateAsync(
        CompleteSaleDocumentCommand command
    ) =>
        new CompleteSaleDocumentCommandValidator(
            new FakeLocalizer(),
            new StubExchangeRateService(null)
        ).TestValidateAsync(command);

    [Fact]
    public async Task GramGold_IsHandedOut()
    {
        var result = await ValidateAsync(Fis(ValuableKind.Gold, KaratFineness.GramGoldKarat));

        result.ShouldNotHaveValidationErrorFor("Items[0].Purity");
    }

    [Theory]
    [InlineData(Karat.Karat22)]
    [InlineData(Karat.Karat14)]
    [InlineData(Karat.Karat8)]
    public async Task GoldOfAnyOtherKarat_IsRefusedOnItsPurityField(Karat purity)
    {
        var result = await ValidateAsync(Fis(ValuableKind.Gold, purity));

        result
            .ShouldHaveValidationErrorFor("Items[0].Purity")
            .WithErrorMessage(ValuableErrors.OnlyGramGoldIsHandedOut.Code);
    }

    /// <summary>The rule is about gold by weight: a silver bar has its own single hallmark, and a coin has none.</summary>
    [Fact]
    public async Task ASilverBar_IsNotCaughtByTheGoldRule()
    {
        var result = await ValidateAsync(Fis(ValuableKind.SilverBar, Karat.Silver999));

        result.ShouldNotHaveValidationErrorFor("Items[0].Purity");
    }

    /// <summary>
    /// The other thing the counter does not hand out, refused the same way — on the field that named it, before
    /// the line itself would (<c>SaleDocumentItem.ForValuable</c>): unbarcoded jewellery leaves by being labelled.
    /// </summary>
    [Fact]
    public async Task UnbarcodedJewellery_IsRefusedOnItsKindField()
    {
        var result = await ValidateAsync(Fis(ValuableKind.GoldJewelry, Karat.Karat14));

        result.ShouldHaveValidationErrorFor("Items[0].Kind").WithErrorMessage(ValuableErrors.NotOnTheCounter.Code);
    }
}
