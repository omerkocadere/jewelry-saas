using FluentValidation.TestHelper;
using KuyumSmart.Application.Common.Interfaces.Authentication;
using KuyumSmart.Application.Valuables.Common;
using KuyumSmart.Application.ValuationSettings.Common;
using KuyumSmart.Application.ValuationSettings.GetSettings;
using KuyumSmart.Application.ValuationSettings.SaveSettings;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.Valuables;
using KuyumSmart.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;

namespace KuyumSmart.Tests.Valuables;

/// <summary>The shop's spread on dollars and euros, as the valuation sheet reads and writes it.</summary>
[Collection(SqlServerCollection.Name)]
public class CurrencyRateSettingsTests(SqlServerFixture fixture)
{
    private const int Us = 1;

    [Fact]
    public async Task AnOrdinarySpread_Saves() =>
        (
            await Validator().TestValidateAsync(Command(new CurrencyRateDto(SettlementUnit.USD, 0.20m, 0.15m)))
        ).ShouldNotHaveAnyValidationErrors();

    /// <summary>The feed quotes only dollars and euros against lira; a sterling spread would price nothing.</summary>
    [Theory]
    [InlineData(SettlementUnit.GBP)]
    [InlineData(SettlementUnit.TRY)]
    [InlineData(SettlementUnit.PureGoldGram)]
    public async Task ASpreadOnANoteTheFeedDoesNotQuoteAgainstLira_IsRefused(SettlementUnit currency)
    {
        var result = await Validator().TestValidateAsync(Command(new CurrencyRateDto(currency, 0.10m, 0.10m)));

        Assert.Contains(result.Errors, e => e.ErrorMessage == "Valuation.CurrencyRateNotQuoted");
    }

    /// <summary>A negative buy margin would pay over the market's bid — a loss on every note taken in.</summary>
    [Fact]
    public async Task ANegativeSpread_IsRefused()
    {
        var result = await Validator()
            .TestValidateAsync(Command(new CurrencyRateDto(SettlementUnit.USD, -0.10m, 0.10m)));

        Assert.Contains(
            result.Errors,
            e => e.PropertyName.EndsWith(nameof(CurrencyRateDto.BuyMargin), StringComparison.Ordinal)
        );
    }

    [Fact]
    public async Task TheSameNoteTwice_IsRefused()
    {
        var result = await Validator()
            .TestValidateAsync(
                Command(
                    new CurrencyRateDto(SettlementUnit.USD, 0.10m, 0.10m),
                    new CurrencyRateDto(SettlementUnit.USD, 0.20m, 0.20m)
                )
            );

        Assert.Contains(result.Errors, e => e.ErrorMessage == "Valuation.DuplicateCurrencyRate");
    }

    [RequiresDockerFact]
    public async Task TheSheetListsBothNotes_WithTheSavedSpreadOrNone()
    {
        await ClearAsync();
        var user = FakeCurrentUser.OnTenant(Us);

        await using (var db = fixture.CreateContext(user))
            Assert.True((await SaveAsync(db, user, new CurrencyRateDto(SettlementUnit.USD, 0.20m, 0.15m))).IsSuccess);

        await using var read = fixture.CreateContext(user);
        var sheet = await SheetAsync(read, user);

        Assert.Equal(
            [new CurrencyRateDto(SettlementUnit.USD, 0.20m, 0.15m), new CurrencyRateDto(SettlementUnit.EUR, 0m, 0m)],
            sheet.CurrencyRates
        );
    }

    /// <summary>Zero on both sides is "no spread of our own", which is what having no row already means.</summary>
    [RequiresDockerFact]
    public async Task SavingNoSpread_RemovesTheRow()
    {
        await ClearAsync();
        var user = FakeCurrentUser.OnTenant(Us);

        await using (var db = fixture.CreateContext(user))
            await SaveAsync(db, user, new CurrencyRateDto(SettlementUnit.USD, 0.20m, 0.15m));

        await using (var db = fixture.CreateContext(user))
            await SaveAsync(db, user, new CurrencyRateDto(SettlementUnit.USD, 0m, 0m));

        await using var read = fixture.CreateContext();
        Assert.False(await read.TenantCurrencyRates.IgnoreQueryFilters().AnyAsync(r => r.TenantId == Us));
    }

    private static SaveValuationSettingsCommandValidator Validator() =>
        new(new FakeLocalizer(), new StubExchangeRateService(gramRate: null), StubGoldCoinCatalog.Empty);

    private static SaveValuationSettingsCommand Command(params CurrencyRateDto[] rates) => new([], [], [], [], rates);

    private static Task<Result> SaveAsync(
        Application.Common.Interfaces.IApplicationDbContext db,
        ICurrentUser user,
        CurrencyRateDto rate
    ) =>
        new SaveValuationSettingsCommandHandler(db, user, TimeProvider.System, new TenantRatesVersion()).Handle(
            Command(rate),
            CancellationToken.None
        );

    private static async Task<ValuationSettingsDto> SheetAsync(
        Application.Common.Interfaces.IApplicationDbContext db,
        ICurrentUser user
    ) =>
        (
            await new GetValuationSettingsQueryHandler(
                db,
                RateSheets.Fresh(db, user),
                new StubExchangeRateService(gramRate: 7_000m)
            ).Handle(new GetValuationSettingsQuery(), CancellationToken.None)
        ).Value;

    private async Task ClearAsync()
    {
        await using var db = fixture.CreateContext();
        await db.TenantCurrencyRates.IgnoreQueryFilters().Where(r => r.TenantId == Us).ExecuteDeleteAsync();
    }
}
