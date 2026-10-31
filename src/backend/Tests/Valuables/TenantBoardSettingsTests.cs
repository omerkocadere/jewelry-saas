using FluentValidation.TestHelper;
using KuyumSmart.Application.Common.Extensions;
using KuyumSmart.Application.Valuables.Common;
using KuyumSmart.Application.ValuationSettings.Common;
using KuyumSmart.Application.ValuationSettings.GetSettings;
using KuyumSmart.Application.ValuationSettings.SaveSettings;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Valuables;
using KuyumSmart.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;

namespace KuyumSmart.Tests.Valuables;

/// <summary>
/// The figures the tenant's board holds beyond a coin's: what it pays, charges and counts a gram of gold as, the
/// silver bar's three, and what it says a gram of fine metal costs.
/// </summary>
/// <remarks>
/// <para>Against a real server because both are rows, and the questions here are about rows: what comes
/// back on the sheet, and what a cleared value leaves behind. A çarpan equal to the hallmark and no row
/// at all price identically, so "did it save" can only be answered by looking at the table.</para>
///
/// <para><b>Its own hallmark and its own currency pair.</b> The SQL classes share one database and run
/// serially, so this class edits the 999 silver bar and the dollar rates while <see cref="ValuerTests"/> keeps
/// 24K and lira — a leftover row from either then cannot make the other's assertion pass or fail for the
/// wrong reason.</para>
/// </remarks>
[Collection(SqlServerCollection.Name)]
public class TenantBoardSettingsTests(SqlServerFixture fixture)
{
    private const int Us = FakeCurrentUser.DefaultTenant;

    /// <summary>A bar hallmark of this class's own — see the class remarks.</summary>
    private const Karat Bar = Karat.Silver999;

    private const decimal FeedHasAltinUsd = 200m;

    // ── The silver bar's row ──────────────────────────────────────────────────

    /// <summary>
    /// <b>The premium case.</b> A stamped bar trades above its metal content, so a satış milyemi and a
    /// çarpan over 1 are the tenant saying so — the only figures on this sheet, besides a gold satış, allowed
    /// past 1. All three come back as they were sent.
    /// </summary>
    [RequiresDockerFact]
    public async Task ABullionRowAboveOne_SavesAndComesBackOnTheSheet()
    {
        await ClearAsync();

        Assert.True((await SaveAsync(bars: [new FinenessRateDto(Bar, 0.9900m, 1.0050m, 1.0020m)])).IsSuccess);

        var row = (await SheetAsync()).SilverBarRates.Single(r => r.Purity == Bar);
        Assert.Equal((0.9900m, 1.0050m, 1.0020m), (row.BuyFineness, row.SellFineness, row.PureFineness));
    }

    /// <summary>
    /// A çarpan equal to the hallmark is not stored: it and no row at all count identically, and keeping
    /// both would be two ways to say one thing — which drift the day the hallmark table is corrected.
    /// </summary>
    [RequiresDockerFact]
    public async Task ABullionRowAtTheHallmark_IsNotStoredAtAll()
    {
        await ClearAsync();
        await SaveAsync(bars: [new FinenessRateDto(Bar, 0.9900m, 1.0050m, 1.0020m)]);

        var hallmark = Bar.GetFineness();
        await SaveAsync(bars: [new FinenessRateDto(Bar, hallmark, hallmark, hallmark)]);

        await using var db = fixture.CreateContext();
        Assert.False(
            await db.TenantSilverBarRates.IgnoreQueryFilters().AnyAsync(r => r.TenantId == Us && r.Purity == Bar)
        );

        // And the sheet still shows the hallmark, so the screen never has to tell the two apart.
        Assert.Equal(Bar.GetFineness(), (await SheetAsync()).SilverBarRates.Single(r => r.Purity == Bar).PureFineness);
    }

    /// <summary>Every hallmark a bar is quoted at comes back whether or not the tenant has set one.</summary>
    [RequiresDockerFact]
    public async Task TheSheetCarriesTheSilverBarsHallmark()
    {
        Assert.Equal(
            KaratFineness.SilverBarKarats.ToHashSet(),
            (await SheetAsync()).SilverBarRates.Select(r => r.Purity).ToHashSet()
        );
    }

    /// <summary>The gold sheet carries every karat, whether or not the tenant has set one — gram altın among them.</summary>
    [RequiresDockerFact]
    public async Task TheSheetCarriesEveryGoldKarat_GramAltinIncluded()
    {
        var gold = (await SheetAsync()).GoldRates.Select(r => r.Purity).ToHashSet();

        Assert.Equal(KaratFineness.GoldKarats.ToHashSet(), gold);
        Assert.Contains(KaratFineness.GramGoldKarat, gold);
    }

    [Fact]
    public async Task ABullionCarpanPastTheDigitSlipCeiling_IsRefused()
    {
        var result = await Validator()
            .TestValidateAsync(Command(bars: [new FinenessRateDto(Bar, 0.99m, 1.005m, 10.02m)]));

        Assert.NotEmpty(result.Errors);
    }

    // ── No setting that loses metal: alış ≤ çarpan ≤ satış, and gold never bought or counted over its mark ────

    [Fact]
    public async Task ABullionBoughtAboveItsCarpan_IsRefused()
    {
        var result = await Validator()
            .TestValidateAsync(Command(bars: [new FinenessRateDto(Bar, 1.003m, 1.005m, 1.002m)]));

        Assert.Contains(result.Errors, e => e.ErrorMessage == "Valuation.BuyOverPure");
    }

    [Fact]
    public async Task ABullionSoldUnderItsCarpan_IsRefused()
    {
        var result = await Validator()
            .TestValidateAsync(Command(bars: [new FinenessRateDto(Bar, 0.990m, 1.001m, 1.002m)]));

        Assert.Contains(result.Errors, e => e.ErrorMessage == "Valuation.SellUnderPure");
    }

    [Theory]
    // Bought over what it counts: every purchase a loss.
    [InlineData(0.900, 0.930, 0.890, "Valuation.BuyOverPure")]
    // Sold under what it counts: every sale a loss.
    [InlineData(0.880, 0.885, 0.890, "Valuation.SellUnderPure")]
    // Counted over the 916 mark: has a refinery will never pay for.
    [InlineData(0.890, 0.930, 0.920, "Valuation.PureOverHallmark")]
    public async Task AGoldRowThatLosesMetal_IsRefused(double buy, double sell, double pure, string error)
    {
        var command = new SaveValuationSettingsCommand(
            [new FinenessRateDto(Karat.Karat22, (decimal)buy, (decimal)sell, (decimal)pure)],
            [],
            [],
            [],
            []
        );

        var result = await Validator().TestValidateAsync(command);

        Assert.Contains(result.Errors, e => e.ErrorMessage == error);
    }

    [Fact]
    public async Task AGoldRowWithAMargin_Saves()
    {
        // The ordinary sheet: bought under the çarpan, sold over it, counted at the mark.
        var command = new SaveValuationSettingsCommand(
            [new FinenessRateDto(Karat.Karat22, 0.890m, 0.930m, 0.916m)],
            [],
            [],
            [],
            []
        );

        (await Validator().TestValidateAsync(command)).ShouldNotHaveAnyValidationErrors();
    }

    /// <summary>
    /// <b>A milyem is a whole number.</b> The sheet types 890, not 0,890 — the way a product's işçilik is typed
    /// — so a figure it cannot show is refused rather than saved: half a milyem on any of the three boxes, and
    /// anything under one milyem, which is what a jeweler's old "0,89" becomes in a box that reads thousandths.
    /// </summary>
    /// <remarks>
    /// Every case breaks no other rule (alış ≤ çarpan ≤ satış, çarpan ≤ the mark), so a single error is the
    /// precision rule and nothing else.
    /// </remarks>
    [Theory]
    [InlineData(0.8925, 0.930, 0.916)] // half a milyem on the alış
    [InlineData(0.890, 0.9305, 0.916)] // … on the satış
    [InlineData(0.890, 0.930, 0.9155)] // … on the çarpan
    [InlineData(0.0009, 0.930, 0.916)] // under one milyem
    public async Task AGoldFigureThatIsNotAWholeMilyem_IsRefused(double buy, double sell, double pure)
    {
        var command = new SaveValuationSettingsCommand(
            [new FinenessRateDto(Karat.Karat22, (decimal)buy, (decimal)sell, (decimal)pure)],
            [],
            [],
            [],
            []
        );

        var result = await Validator().TestValidateAsync(command);

        Assert.Single(result.Errors);
    }

    [Fact]
    public async Task ABullionFigureThatIsNotAWholeMilyem_IsRefused()
    {
        var result = await Validator()
            .TestValidateAsync(Command(bars: [new FinenessRateDto(Bar, 0.9900m, 1.0055m, 1.0020m)]));

        Assert.Single(result.Errors);
    }

    [Fact]
    public async Task ASilverBarFigureForAHallmarkNoBarIsHeldAt_IsRefused()
    {
        var result = await Validator()
            .TestValidateAsync(Command(bars: [new FinenessRateDto(Karat.Karat18, 0.750m, 0.750m, 0.750m)]));

        Assert.Contains(result.Errors, e => e.ErrorMessage == "Valuation.SilverBarRateNotQuoted");
    }

    /// <summary>
    /// <b>Gram altın is the 24K row of the gold sheet</b>, so it may be sold above its metal — a satış over 1 is the
    /// premium a certified piece carries — while what the tenant pays and counts stays at or under the mark.
    /// </summary>
    [Fact]
    public async Task AGramAltinSoldAboveItsMark_Saves()
    {
        var command = new SaveValuationSettingsCommand(
            [new FinenessRateDto(Karat.Karat24, 0.985m, 1.005m, 0.995m)],
            [],
            [],
            [],
            []
        );

        (await Validator().TestValidateAsync(command)).ShouldNotHaveAnyValidationErrors();
    }

    [Theory]
    [InlineData(1.001, 1.005, 1.001)] // bought and counted over 1000
    [InlineData(0.990, 1.005, 1.000)] // counted over the 995 mark
    public async Task GoldCountedOverItsMark_IsRefused(double buy, double sell, double pure)
    {
        var command = new SaveValuationSettingsCommand(
            [new FinenessRateDto(Karat.Karat24, (decimal)buy, (decimal)sell, (decimal)pure)],
            [],
            [],
            [],
            []
        );

        var result = await Validator().TestValidateAsync(command);

        Assert.NotEmpty(result.Errors);
    }

    // ── The tenant's own has fiyatı ─────────────────────────────────────────────

    [RequiresDockerFact]
    public async Task TheTenantsHasFiyati_SavesAndComesBackWithTheMomentItWasSet()
    {
        await ClearAsync();

        Assert.True(
            (await SaveAsync(fineRates: [new FineRateInput(FineMetal.Gold, DisplayCurrency.USD, 195m)])).IsSuccess
        );

        var row = (await SheetAsync()).FineRates.Single(r =>
            r.Metal == FineMetal.Gold && r.Currency == DisplayCurrency.USD
        );

        Assert.Equal(195m, row.GramPrice);
        Assert.NotNull(row.SetAt);
    }

    /// <summary>
    /// <b>A has fiyatı is for one day.</b> Yesterday's figure counts for nothing today: the pair reads the
    /// feed, and the screen shows it empty, ready for today's figure.
    /// </summary>
    [RequiresDockerFact]
    public async Task YesterdaysHasFiyati_NoLongerCounts()
    {
        await ClearAsync();
        await SetDollarFigureAsync(195m, TimeProvider.System.GetTenantToday().AddDays(-1));

        var row = (await SheetAsync()).FineRates.Single(r =>
            r.Metal == FineMetal.Gold && r.Currency == DisplayCurrency.USD
        );

        Assert.Null(row.GramPrice);
        Assert.Null(row.SetAt);
    }

    /// <summary>
    /// Typing yesterday's number again this morning is today's figure — the save stamps the day even
    /// when the price itself did not change, or the row would stay yesterday's and count for nothing.
    /// </summary>
    [RequiresDockerFact]
    public async Task ReEnteringYesterdaysFigure_MakesItTodays()
    {
        await ClearAsync();
        await SetDollarFigureAsync(195m, TimeProvider.System.GetTenantToday().AddDays(-1));

        await SaveAsync(fineRates: [new FineRateInput(FineMetal.Gold, DisplayCurrency.USD, 195m)]);

        var row = (await SheetAsync()).FineRates.Single(r =>
            r.Metal == FineMetal.Gold && r.Currency == DisplayCurrency.USD
        );
        Assert.Equal(195m, row.GramPrice);
    }

    private async Task SetDollarFigureAsync(decimal gramPrice, DateOnly day)
    {
        await using var db = fixture.CreateContext();

        db.TenantFineRates.Add(
            new TenantFineRate
            {
                TenantId = Us,
                Metal = FineMetal.Gold,
                Currency = DisplayCurrency.USD,
                GramPrice = gramPrice,
                Day = day,
            }
        );
        await db.SaveChangesAsync(CancellationToken.None);
    }

    /// <summary>
    /// <b>Null is the whole of "go back to the market".</b> There is no second endpoint and no flag: a
    /// cleared pair is an absent row, and an absent row reads the feed.
    /// </summary>
    [RequiresDockerFact]
    public async Task AClearedHasFiyati_LeavesNoRowAndNoFigure()
    {
        await ClearAsync();
        await SaveAsync(fineRates: [new FineRateInput(FineMetal.Gold, DisplayCurrency.USD, 195m)]);

        await SaveAsync(fineRates: [new FineRateInput(FineMetal.Gold, DisplayCurrency.USD, null)]);

        await using var db = fixture.CreateContext();
        Assert.False(
            await db
                .TenantFineRates.IgnoreQueryFilters()
                .AnyAsync(r => r.TenantId == Us && r.Metal == FineMetal.Gold && r.Currency == DisplayCurrency.USD)
        );

        var row = (await SheetAsync()).FineRates.Single(r =>
            r.Metal == FineMetal.Gold && r.Currency == DisplayCurrency.USD
        );

        Assert.Null(row.GramPrice);
        Assert.Null(row.SetAt);
    }

    /// <summary>
    /// The feed's own figure rides along beside the tenant's. It prices nothing — it is what lets the screen
    /// show how far a tenant figure has drifted, which is this model's answer to a tenant price going stale
    /// without a chore every morning.
    /// </summary>
    [RequiresDockerFact]
    public async Task TheSheetCarriesTheFeedsFigureBesideTheTenants()
    {
        await ClearAsync();
        await SaveAsync(fineRates: [new FineRateInput(FineMetal.Gold, DisplayCurrency.USD, 195m)]);

        var row = (await SheetAsync()).FineRates.Single(r =>
            r.Metal == FineMetal.Gold && r.Currency == DisplayCurrency.USD
        );

        Assert.Equal(195m, row.GramPrice);
        Assert.Equal(FeedHasAltinUsd, row.FeedGramPrice);
        Assert.Equal(StubExchangeRateService.QuotedAt, row.FeedAsOf);
    }

    /// <summary>Six pairs, because a rate is a fact about exactly one metal and one money.</summary>
    [RequiresDockerFact]
    public async Task TheSheetCarriesEveryMetalAndCurrencyPair()
    {
        var expected = (
            from metal in Enum.GetValues<FineMetal>()
            from currency in Enum.GetValues<DisplayCurrency>()
            select (metal, currency)
        ).ToHashSet();

        var rows = (await SheetAsync()).FineRates.Select(r => (r.Metal, r.Currency)).ToHashSet();

        Assert.Equal(expected, rows);
    }

    /// <summary>
    /// Zero is refused rather than read as "clear this". Clearing is <c>null</c>; a tenant that typed a zero
    /// meant something else, and a board carrying it would divide every money leg by nothing.
    /// </summary>
    [Fact]
    public async Task AZeroHasFiyati_IsRefused()
    {
        var result = await Validator()
            .TestValidateAsync(Command(fineRates: [new FineRateInput(FineMetal.Gold, DisplayCurrency.TRY, 0m)]));

        Assert.NotEmpty(result.Errors);
    }

    /// <summary>
    /// <b>A slipped digit matters more here than on a fiş.</b> A tenant figure outranks the feed and stays in
    /// force, so one typed wrong misprices every document until somebody notices.
    /// </summary>
    [Fact]
    public async Task AHasFiyatiFarFromTheLastKnownOne_IsRefused()
    {
        var result = await Validator(lastKnown: 7_000m)
            .TestValidateAsync(Command(fineRates: [new FineRateInput(FineMetal.Gold, DisplayCurrency.TRY, 700m)]));

        Assert.Contains(result.Errors, e => e.ErrorMessage == "Validation.Rate.Implausible");
    }

    /// <summary>A cleared pair skips every bound, which is what makes clearing always possible.</summary>
    [Fact]
    public async Task AClearedPair_PassesEveryBound()
    {
        var result = await Validator(lastKnown: 7_000m)
            .TestValidateAsync(Command(fineRates: [new FineRateInput(FineMetal.Gold, DisplayCurrency.TRY, null)]));

        Assert.Empty(result.Errors);
    }

    // ── Harness ───────────────────────────────────────────────────────────────

    private static SaveValuationSettingsCommandValidator Validator(decimal? lastKnown = null) =>
        new(
            new FakeLocalizer(),
            new StubExchangeRateService(
                gramRate: null,
                lastKnown: lastKnown,
                asOf: lastKnown is null ? null : StubExchangeRateService.QuotedAt
            ),
            StubGoldCoinCatalog.Empty
        );

    private static SaveValuationSettingsCommand Command(
        IReadOnlyList<FinenessRateDto>? bars = null,
        IReadOnlyList<FineRateInput>? fineRates = null
    ) => new([], [], bars ?? [], fineRates ?? [], []);

    private async Task<Result> SaveAsync(
        IReadOnlyList<FinenessRateDto>? bars = null,
        IReadOnlyList<FineRateInput>? fineRates = null
    )
    {
        var user = FakeCurrentUser.OnTenant(Us);
        await using var db = fixture.CreateContext(user);

        return await new SaveValuationSettingsCommandHandler(db, TimeProvider.System, new TenantRatesVersion()).Handle(
            Command(bars, fineRates),
            CancellationToken.None
        );
    }

    private async Task<ValuationSettingsDto> SheetAsync()
    {
        var user = FakeCurrentUser.OnTenant(Us);
        await using var db = fixture.CreateContext(user);

        var handler = new GetValuationSettingsQueryHandler(
            db,
            RateSheets.Fresh(db),
            new StubExchangeRateService(
                gramRate: null,
                lastKnown: FeedHasAltinUsd,
                asOf: StubExchangeRateService.QuotedAt
            )
        );

        var settings = await handler.Handle(new GetValuationSettingsQuery(), CancellationToken.None);

        return settings.Value;
    }

    /// <summary>This class's own rows, gone — so each test starts from "the tenant has set nothing".</summary>
    private async Task ClearAsync()
    {
        await using var db = fixture.CreateContext();

        await db
            .TenantSilverBarRates.IgnoreQueryFilters()
            .Where(r => r.TenantId == Us && r.Purity == Bar)
            .ExecuteDeleteAsync(CancellationToken.None);

        await db
            .TenantFineRates.IgnoreQueryFilters()
            .Where(r => r.TenantId == Us && r.Currency == DisplayCurrency.USD)
            .ExecuteDeleteAsync(CancellationToken.None);
    }
}
