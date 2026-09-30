using FluentValidation.TestHelper;
using KuyumSmart.Application.ValuationSettings.Common;
using KuyumSmart.Application.ValuationSettings.SaveSettings;
using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Valuables;
using KuyumSmart.Tests.TestSupport;

namespace KuyumSmart.Tests.Valuables;

/// <summary>
/// A scrap milyem is set for a gold karat and for nothing else.
/// </summary>
/// <remarks>
/// Scrap is only gold — the one silver a drawer holds is a bar, priced off the market's quote. A silver
/// purity row would be saved, shown on no sheet and read by no price, so the save refuses it rather than
/// keep a setting that changes nothing.
/// </remarks>
public class ScrapRatesAreGoldOnlyTests
{
    private static readonly SaveValuationSettingsCommandValidator Validator = new(
        new FakeLocalizer(),
        new StubExchangeRateService(gramRate: null),
        StubGoldCoinCatalog.Empty
    );

    private static SaveValuationSettingsCommand Sheet(params Karat[] purities) =>
        new([.. purities.Select(p => new FinenessRateDto(p, p.GetFineness(), p.GetFineness(), p.GetFineness()))], [], [], [], []);

    public static TheoryData<Karat> SilverPurities() => [.. KaratFineness.SilverKarats];

    [Theory]
    [MemberData(nameof(SilverPurities))]
    public async Task ASilverPurityRow_IsRefused(Karat purity)
    {
        var result = await Validator.TestValidateAsync(Sheet(Karat.Karat22, purity));

        Assert.Contains(result.Errors, e => e.ErrorMessage == "Valuation.ScrapRateNotGold");
    }

    [Fact]
    public async Task APurityOutsideTheEnum_ReadsAsOneMessage()
    {
        var result = await Validator.TestValidateAsync(
            new SaveValuationSettingsCommand([new((Karat)23, 0.9m, 0.9m, 0.9m)], [], [], [], [])
        );

        Assert.Single(result.Errors);
    }

    [Fact]
    public async Task TheSheetATenantStartsWith_Saves()
    {
        // Exactly what the settings screen loads and sends back untouched.
        var purities = ValuationRates.DefaultScrapRates().Select(r => r.Purity).ToArray();

        var result = await Validator.TestValidateAsync(Sheet(purities));

        result.ShouldNotHaveAnyValidationErrors();
    }
}
