using FluentValidation.TestHelper;
using KuyumSmart.Application.Common.Interfaces;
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

/// <summary>
/// The has line of a shop's boards: its own alış and satış milyem on a gram of has, × the live has rate.
/// </summary>
[Collection(SqlServerCollection.Name)]
public class PureGoldRateTests(SqlServerFixture fixture)
{
    private const int Us = 1;
    private const int TheOtherShop = 2;

    /// <summary>The has rate the worked examples below are read against — a morning in September 2026.</summary>
    private const decimal HasRate = 6_592.95m;

    // ── What may be saved ────────────────────────────────────────────────────────────────────────

    [Theory]
    [InlineData(0.995, 1.005)]
    [InlineData(1, 1)]
    public async Task AnOrdinaryHasSpread_Saves(decimal buy, decimal sell) =>
        (
            await Validator().TestValidateAsync(Command(new PureGoldRateDto(buy, sell)))
        ).ShouldNotHaveAnyValidationErrors();

    /// <summary>A save of another card leaves the has line out, and that is a whole answer.</summary>
    [Fact]
    public async Task ASheetThatLeavesTheHasLineOut_Saves() =>
        (await Validator().TestValidateAsync(Command(null))).ShouldNotHaveAnyValidationErrors();

    /// <summary>Paying more than a gram of has for a gram of has loses metal on every purchase.</summary>
    [Fact]
    public async Task BuyingHasAboveHas_IsRefused()
    {
        var result = await Validator().TestValidateAsync(Command(new PureGoldRateDto(1.001m, 1.005m)));

        Assert.Contains(result.Errors, e => e.ErrorMessage == "Valuation.PureGoldBuyOverHas");
    }

    /// <summary>Selling a gram of has for less than a gram of has loses metal on every sale.</summary>
    [Fact]
    public async Task SellingHasBelowHas_IsRefused()
    {
        var result = await Validator().TestValidateAsync(Command(new PureGoldRateDto(0.995m, 0.999m)));

        Assert.Contains(result.Errors, e => e.ErrorMessage == "Valuation.PureGoldSellUnderHas");
    }

    [Theory]
    [InlineData(0, 1.005)] // pays nothing for the customer's gold
    [InlineData(0.995, 2.5)] // a slipped digit: no gram of has sells at two and a half
    [InlineData(0.9951, 1.005)] // half a milyem: the sheet types whole milyem, so it could not show it back
    [InlineData(0.0009, 1.005)] // under one milyem — a jeweler's old "0,9" in a box that now reads thousandths
    [InlineData(0.99512, 1.005)] // a fifth decimal the column would round away
    public async Task AFigureOutsideWhatTheColumnHoldsOrAShopCharges_IsRefused(decimal buy, decimal sell)
    {
        var result = await Validator().TestValidateAsync(Command(new PureGoldRateDto(buy, sell)));

        Assert.False(result.IsValid);
    }

    // ── The sheet and the board ──────────────────────────────────────────────────────────────────

    /// <summary>A shop that has set nothing quotes has at itself, and the sheet says so rather than leaving a gap.</summary>
    [RequiresDockerFact]
    public async Task AShopThatSetNothing_ReadsOneAndOne_AndQuotesHasAtTheRate()
    {
        await ClearAsync();
        var user = FakeCurrentUser.OnTenant(Us);

        await using var db = fixture.CreateContext(user);

        Assert.Equal(new PureGoldRateDto(1m, 1m), (await SheetAsync(db, user)).PureGoldRate);
        Assert.Equal((HasRate, HasRate), await QuoteAsync(db));
    }

    /// <summary>
    /// 0,995 and 1,005 on a has rate of 6.592,95: the board pays 6.559,99 for a gram of has and asks 6.625,91.
    /// </summary>
    [RequiresDockerFact]
    public async Task ASavedSpread_IsWhatTheSheetShows_AndWhatTheHasLineQuotes()
    {
        await ClearAsync();
        var user = FakeCurrentUser.OnTenant(Us);

        await using (var db = fixture.CreateContext(user))
            Assert.True((await SaveAsync(db, new PureGoldRateDto(0.995m, 1.005m))).IsSuccess);

        await using var read = fixture.CreateContext(user);

        Assert.Equal(new PureGoldRateDto(0.995m, 1.005m), (await SheetAsync(read, user)).PureGoldRate);
        Assert.Equal((6_559.99m, 6_625.91m), await QuoteAsync(read));
    }

    /// <summary>1 and 1 is the has itself — what having no row already means — so it is not kept as a row.</summary>
    [RequiresDockerFact]
    public async Task SavingOneAndOne_RemovesTheRow()
    {
        await ClearAsync();
        var user = FakeCurrentUser.OnTenant(Us);

        await using (var db = fixture.CreateContext(user))
            await SaveAsync(db, new PureGoldRateDto(0.995m, 1.005m));

        await using (var db = fixture.CreateContext(user))
            await SaveAsync(db, new PureGoldRateDto(1m, 1m));

        Assert.False(await AnyRowAsync());
    }

    /// <summary>The screen saves one card at a time; saving the scrap card must not reset the has line.</summary>
    [RequiresDockerFact]
    public async Task ASaveThatLeavesTheHasLineOut_LeavesItAlone()
    {
        await ClearAsync();
        var user = FakeCurrentUser.OnTenant(Us);

        await using (var db = fixture.CreateContext(user))
            await SaveAsync(db, new PureGoldRateDto(0.995m, 1.005m));

        await using (var db = fixture.CreateContext(user))
            Assert.True((await SaveAsync(db, rate: null)).IsSuccess);

        await using var read = fixture.CreateContext(user);
        Assert.Equal(new PureGoldRateDto(0.995m, 1.005m), (await SheetAsync(read, user)).PureGoldRate);
    }

    /// <summary>
    /// Two shops, two has lines: each reads its own, and a request belonging to no shop reads the has itself —
    /// never a stranger's spread, and never a throw on finding two rows where it expects one.
    /// </summary>
    /// <remarks>
    /// The rate sheet reads through the tenant filter, which gives a shop its own row and a unit of work with no
    /// shop none; <c>SingleOrDefault</c> over both shops' rows would throw, and over one would quote a stranger's
    /// has.
    /// </remarks>
    [RequiresDockerFact]
    public async Task EachShopReadsItsOwnHasLine_AndNoShopReadsTheHasItself()
    {
        await ClearAsync();

        await using (var seed = fixture.CreateContext())
        {
            seed.TenantPureGoldRates.AddRange(
                new TenantPureGoldRate
                {
                    TenantId = Us,
                    BuyFineness = 0.995m,
                    SellFineness = 1.005m,
                },
                new TenantPureGoldRate
                {
                    TenantId = TheOtherShop,
                    BuyFineness = 0.990m,
                    SellFineness = 1.010m,
                }
            );
            await seed.SaveChangesAsync();
        }

        Assert.Equal(new PureGoldRateDto(0.995m, 1.005m), await PureGoldRateAsync(FakeCurrentUser.OnTenant(Us)));
        Assert.Equal(
            new PureGoldRateDto(0.990m, 1.010m),
            await PureGoldRateAsync(FakeCurrentUser.OnTenant(TheOtherShop))
        );
        Assert.Equal(new PureGoldRateDto(1m, 1m), await PureGoldRateAsync(FakeCurrentUser.SuperAdmin()));
    }

    /// <summary>No rate from the feed is no price on the has line — never a zero a customer could be held to.</summary>
    [RequiresDockerFact]
    public async Task AQuietFeed_QuotesNoHas()
    {
        await ClearAsync();
        var user = FakeCurrentUser.OnTenant(Us);
        await using var db = fixture.CreateContext(user);

        var valuation = new ValuationService(
            RateSheets.Fresh(db),
            new StubExchangeRateService(gramRate: null),
            StubGoldCoinCatalog.Empty
        );

        Assert.Null(await valuation.QuotePureGoldAsync(ValuationSide.Buy, DisplayCurrency.TRY));
    }

    private static SaveValuationSettingsCommandValidator Validator() =>
        new(new FakeLocalizer(), new StubExchangeRateService(gramRate: null), StubGoldCoinCatalog.Empty);

    private static SaveValuationSettingsCommand Command(PureGoldRateDto? rate) => new([], [], [], [], [], rate);

    private static Task<Result> SaveAsync(IApplicationDbContext db, PureGoldRateDto? rate) =>
        new SaveValuationSettingsCommandHandler(db, TimeProvider.System, new TenantRatesVersion()).Handle(
            Command(rate),
            CancellationToken.None
        );

    private static async Task<ValuationSettingsDto> SheetAsync(IApplicationDbContext db, ICurrentUser user) =>
        (
            await new GetValuationSettingsQueryHandler(
                db,
                user,
                RateSheets.Fresh(db),
                new StubExchangeRateService(gramRate: HasRate)
            ).Handle(new GetValuationSettingsQuery(), CancellationToken.None)
        ).Value;

    private static async Task<(decimal? Buy, decimal? Sell)> QuoteAsync(IApplicationDbContext db)
    {
        var valuation = new ValuationService(
            RateSheets.Fresh(db),
            new StubExchangeRateService(gramRate: HasRate),
            StubGoldCoinCatalog.Empty
        );

        return (
            await valuation.QuotePureGoldAsync(ValuationSide.Buy, DisplayCurrency.TRY),
            await valuation.QuotePureGoldAsync(ValuationSide.Sell, DisplayCurrency.TRY)
        );
    }

    private async Task<PureGoldRateDto> PureGoldRateAsync(ICurrentUser user)
    {
        await using var db = fixture.CreateContext(user);
        return (await SheetAsync(db, user)).PureGoldRate;
    }

    private async Task<bool> AnyRowAsync()
    {
        await using var db = fixture.CreateContext();
        return await db.TenantPureGoldRates.IgnoreQueryFilters().AnyAsync(r => r.TenantId == Us);
    }

    private async Task ClearAsync()
    {
        await using var db = fixture.CreateContext();
        await db
            .TenantPureGoldRates.IgnoreQueryFilters()
            .Where(r => r.TenantId == Us || r.TenantId == TheOtherShop)
            .ExecuteDeleteAsync();
    }
}
