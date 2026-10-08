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
    ) => new CompleteSaleDocumentCommandValidator(new FakeLocalizer(), new StubExchangeRateService(null)).TestValidateAsync(command);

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
}
