using FluentValidation.TestHelper;
using KuyumSmart.Application.ValuationSettings.SaveSettings;
using KuyumSmart.Tests.TestSupport;

namespace KuyumSmart.Tests.Valuables;

/// <summary>
/// A settings body that leaves one of the four lists out is refused as a bad request.
/// </summary>
/// <remarks>
/// The JSON binder leaves an omitted list null, and the sheet-wide duplicate rules used to dereference
/// it — a 500 for what is the caller's mistake. The screen always sends all four; a script need not.
/// </remarks>
public class ValuationSheetListsTests
{
    private static readonly SaveValuationSettingsCommandValidator Validator = new(
        new FakeLocalizer(),
        new StubExchangeRateService(gramRate: null),
        StubGoldCoinCatalog.Empty
    );

    public static TheoryData<string> Lists() =>
        [
            nameof(SaveValuationSettingsCommand.GoldRates),
            nameof(SaveValuationSettingsCommand.CoinRates),
            nameof(SaveValuationSettingsCommand.SilverBarRates),
            nameof(SaveValuationSettingsCommand.FineRates),
        ];

    [Theory]
    [MemberData(nameof(Lists))]
    public async Task ALeftOutList_IsAValidationError(string list)
    {
        var sheet = new SaveValuationSettingsCommand(
            list == nameof(SaveValuationSettingsCommand.GoldRates) ? null! : [],
            list == nameof(SaveValuationSettingsCommand.CoinRates) ? null! : [],
            list == nameof(SaveValuationSettingsCommand.SilverBarRates) ? null! : [],
            list == nameof(SaveValuationSettingsCommand.FineRates) ? null! : [],
            []
        );

        var result = await Validator.TestValidateAsync(sheet);

        result.ShouldHaveValidationErrorFor(list);
    }
}
