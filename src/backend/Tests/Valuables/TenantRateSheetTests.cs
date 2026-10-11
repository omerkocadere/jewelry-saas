using KuyumSmart.Application.Common.Behaviours;
using KuyumSmart.Application.Common.Interfaces;
using KuyumSmart.Application.Common.Interfaces.Authentication;
using KuyumSmart.Application.Valuables.Common;
using KuyumSmart.Application.ValuationSettings.Common;
using KuyumSmart.Application.ValuationSettings.GetSettings;
using KuyumSmart.Application.ValuationSettings.SaveSettings;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Tenants;
using KuyumSmart.Domain.Valuables;
using KuyumSmart.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;

namespace KuyumSmart.Tests.Valuables;

/// <summary>
/// Whose milyem is a document measured against — and what the answer is when the request belongs to
/// no shop at all.
/// </summary>
/// <remarks>
/// <para><b>The global tenant filter cannot answer this.</b> It reads
/// <c>CurrentTenantId == null || e.TenantId == CurrentTenantId</c>, so a SuperAdmin request — whose
/// tenant is null — is a bypass and gets every shop's rows. Keyed by hallmark or by coin that is a
/// duplicate-key throw with two shops configured and, with one, a document quietly priced against a
/// stranger's figures. Neither shows up on any screen.</para>
///
/// <para>Against a real server because the question <i>is</i> the query: which rows come back for
/// whom. Nothing in-memory proves how an explicit predicate composes with a global filter that is
/// itself conditional.</para>
/// </remarks>
[Collection(SqlServerCollection.Name)]
public class TenantRateSheetTests(SqlServerFixture fixture)
{
    private const int Us = 1;
    private const int TheOtherShop = 2;

    /// <summary>The hallmark both shops price — and neither of them counts at.</summary>
    private const Karat Purity = Karat.Karat14;

    private const decimal OurPureFineness = 0.5700m;
    private const decimal TheirPureFineness = 0.5400m;

    /// <summary>What each shop pays for a gram of 14K — the figure <c>ValuationService</c> quotes on.</summary>
    private const decimal OurBuyFineness = 0.5600m;
    private const decimal TheirBuyFineness = 0.5000m;

    private const decimal HasAltinTry = 7_000m;

    /// <summary>The çeyrek both shops book differently — and the catalog convention neither books at.</summary>
    private const string CoinCode = "CEYREK_TEST";
    private const decimal CatalogCoinHas = 1.605m;
    private const decimal OurCoinHas = 1.610m;
    private const decimal TheirCoinHas = 1.590m;

    [RequiresDockerFact]
    public async Task EachShopReadsItsOwnMilyem_AndOnlyItsOwn()
    {
        await SeedTwoShopsAsync();

        Assert.Equal(OurPureFineness, await PureFinenessAsync(FakeCurrentUser.OnTenant(Us)));
        Assert.Equal(TheirPureFineness, await PureFinenessAsync(FakeCurrentUser.OnTenant(TheOtherShop)));
    }

    /// <summary>
    /// <b>No tenant means no rows, never every tenant's.</b> Left to the global filter this read
    /// returned both shops' 14K rows and <c>ToDictionaryAsync</c> threw on the duplicate hallmark —
    /// and with only one other shop configured it would not have thrown at all, it would have priced
    /// the request against that shop's milyem.
    /// </summary>
    [RequiresDockerFact]
    public async Task ARequestBelongingToNoShop_GetsNoRowsRatherThanEveryShops()
    {
        await SeedTwoShopsAsync();

        var platformAdmin = FakeCurrentUser.SuperAdmin();
        await using var db = fixture.CreateContext(platformAdmin);
        var sheet = RateSheets.Fresh(db, platformAdmin);

        Assert.Empty(await sheet.GoldAsync(CancellationToken.None));
        Assert.Empty(await sheet.CoinsAsync(CancellationToken.None));
    }

    /// <summary>
    /// The board is one consumer, and it has to read through the sheet — so a request with no shop
    /// lands on the hallmark rather than on the shop next door's figure.
    /// </summary>
    [RequiresDockerFact]
    public async Task TheBoardMeasuresAgainstTheRequestsOwnShop()
    {
        await SeedTwoShopsAsync();

        Assert.Equal(OurPureFineness, await BoardFinenessAsync(FakeCurrentUser.OnTenant(Us)));
        Assert.Equal(TheirPureFineness, await BoardFinenessAsync(FakeCurrentUser.OnTenant(TheOtherShop)));
        Assert.Equal(Purity.GetFineness(), await BoardFinenessAsync(FakeCurrentUser.SuperAdmin()));
    }

    /// <summary>
    /// The POS quote path is the other consumer, and it had the same hole. Scrap prices at
    /// <c>buying milyem × has rate</c>, so the milyem is readable straight off the unit price.
    /// </summary>
    [RequiresDockerFact]
    public async Task ThePosQuoteIsPricedOnTheRequestsOwnShop()
    {
        await SeedTwoShopsAsync();

        Assert.Equal(OurBuyFineness * HasAltinTry, await QuotedGramPriceAsync(FakeCurrentUser.OnTenant(Us)));
        Assert.Equal(
            TheirBuyFineness * HasAltinTry,
            await QuotedGramPriceAsync(FakeCurrentUser.OnTenant(TheOtherShop))
        );
        Assert.Equal(Purity.GetFineness() * HasAltinTry, await QuotedGramPriceAsync(FakeCurrentUser.SuperAdmin()));
    }

    // ── The settings screens, which edit the sheets the rest of this class reads ──────────────────

    /// <summary>
    /// The two settings screens read the shop that asked, and a request belonging to none falls back
    /// to the hallmark and the catalog rather than reading a stranger's sheet.
    /// </summary>
    /// <remarks>
    /// Both queries read the rows off <see cref="TenantRateSheet"/> for exactly this reason. Straight
    /// off the context they leaned on the global filter, whose null-tenant arm is a bypass: keyed by
    /// hallmark and by coin, two configured shops make <c>ToDictionaryAsync</c> throw, and one makes the
    /// screen show a stranger's margins as the shop's own.
    /// </remarks>
    [RequiresDockerFact]
    public async Task TheSettingsScreensRead_TheRequestsOwnShop_AndNoShopReadsTheConventions()
    {
        await SeedTwoShopsAsync();

        Assert.Equal(OurPureFineness, await SavedFinenessAsync(FakeCurrentUser.OnTenant(Us)));
        Assert.Equal(TheirPureFineness, await SavedFinenessAsync(FakeCurrentUser.OnTenant(TheOtherShop)));
        Assert.Equal(Purity.GetFineness(), await SavedFinenessAsync(FakeCurrentUser.SuperAdmin()));

        Assert.Equal(OurCoinHas, await SavedCoinHasAsync(FakeCurrentUser.OnTenant(Us)));
        Assert.Equal(TheirCoinHas, await SavedCoinHasAsync(FakeCurrentUser.OnTenant(TheOtherShop)));
        Assert.Equal(CatalogCoinHas, await SavedCoinHasAsync(FakeCurrentUser.SuperAdmin()));
    }

    /// <summary>
    /// Every coin row carries the catalog's figure beside the shop's, so the screen's "back to the default" puts
    /// back the market's 1,605 — not a number it remembered.
    /// </summary>
    [RequiresDockerFact]
    public async Task ACoinRow_CarriesTheCatalogsFigure_BesideTheShops()
    {
        await SeedTwoShopsAsync();
        var us = FakeCurrentUser.OnTenant(Us);

        await using var db = fixture.CreateContext(us);
        var row = (await SheetAsync(db, us)).CoinRates.Single(r => r.Code == CoinCode);

        Assert.Equal((OurCoinHas, CatalogCoinHas), (row.PureGoldGrams, row.CatalogPureGoldGrams));
    }

    /// <summary>A shop editing its own sheet leaves the shop next door's figures exactly as they were.</summary>
    [RequiresDockerFact]
    public async Task SavingOneShopsSheets_LeavesTheOtherShopsAlone()
    {
        await SeedTwoShopsAsync();

        var us = FakeCurrentUser.OnTenant(Us);
        await using var db = fixture.CreateContext(us);

        Assert.True((await SaveScrapAsync(db, us, pureFineness: 0.5800m)).IsSuccess);
        Assert.True((await SaveCoinAsync(db, us, pureGoldGrams: 1.6200m)).IsSuccess);

        Assert.Equal(0.5800m, await SavedFinenessAsync(FakeCurrentUser.OnTenant(Us)));
        Assert.Equal(1.6200m, await SavedCoinHasAsync(FakeCurrentUser.OnTenant(Us)));

        Assert.Equal(TheirPureFineness, await SavedFinenessAsync(FakeCurrentUser.OnTenant(TheOtherShop)));
        Assert.Equal(TheirCoinHas, await SavedCoinHasAsync(FakeCurrentUser.OnTenant(TheOtherShop)));
    }

    /// <summary>
    /// <b>A save belonging to no shop is refused, not applied to whatever came back.</b>
    /// </summary>
    /// <remarks>
    /// The write side cannot read through the sheet — it needs tracked rows — so it writes the same
    /// predicate out, for the shop the request stands in; a request with no tenant to write for never
    /// reaches it (<c>TenantValidationBehaviour</c>: the command is tenant-scoped and opens itself to
    /// nobody else). Left to the global filter the load returned both shops' rows and threw on the
    /// duplicate key; a single other shop configured and it would not have thrown at all, it would
    /// have overwritten that shop's sheet.
    /// </remarks>
    [RequiresDockerFact]
    public async Task ASaveBelongingToNoShop_IsRefused_AndMovesNobodysFigures()
    {
        await SeedTwoShopsAsync();

        var platformAdmin = FakeCurrentUser.SuperAdmin();
        await using var db = fixture.CreateContext(platformAdmin);

        var scrap = await SaveScrapAsync(db, platformAdmin, pureFineness: 0.4000m);
        var coins = await SaveCoinAsync(db, platformAdmin, pureGoldGrams: 1.1000m);

        Assert.Equal(TenantErrors.MissingContext, scrap.Error);
        Assert.Equal(TenantErrors.MissingContext, coins.Error);

        Assert.Equal(OurPureFineness, await SavedFinenessAsync(FakeCurrentUser.OnTenant(Us)));
        Assert.Equal(TheirPureFineness, await SavedFinenessAsync(FakeCurrentUser.OnTenant(TheOtherShop)));
        Assert.Equal(OurCoinHas, await SavedCoinHasAsync(FakeCurrentUser.OnTenant(Us)));
        Assert.Equal(TheirCoinHas, await SavedCoinHasAsync(FakeCurrentUser.OnTenant(TheOtherShop)));
    }

    /// <summary>The has milyemi the scrap settings screen shows <paramref name="user"/>.</summary>
    private async Task<decimal> SavedFinenessAsync(ICurrentUser user)
    {
        await using var db = fixture.CreateContext(user);
        var settings = await SheetAsync(db, user);

        return settings.GoldRates.Single(row => row.Purity == Purity).PureFineness;
    }

    /// <summary>The hasa dönüşüm çarpanı the settings screen shows <paramref name="user"/> for the coin.</summary>
    private async Task<decimal> SavedCoinHasAsync(ICurrentUser user)
    {
        await using var db = fixture.CreateContext(user);
        var settings = await SheetAsync(db, user);

        return settings.CoinRates.Single(row => row.Code == CoinCode).PureGoldGrams;
    }

    private static async Task<ValuationSettingsDto> SheetAsync(IApplicationDbContext db, ICurrentUser user)
    {
        var handler = new GetValuationSettingsQueryHandler(
            db,
            user,
            RateSheets.Fresh(db, user),
            new StubExchangeRateService(HasAltinTry)
        );

        var settings = await handler.Handle(new GetValuationSettingsQuery(), CancellationToken.None);

        return settings.Value;
    }

    /// <summary>
    /// A save as a request makes it: past the tenant gate, then the handler. The command is tenant-scoped, and
    /// "a request with no shop is refused" is the gate's to say — the handler behind it opens on the shop's id.
    /// </summary>
    private static Task<Result> SaveAsync(
        IApplicationDbContext db,
        ICurrentUser user,
        SaveValuationSettingsCommand command
    ) =>
        new TenantValidationBehaviour<SaveValuationSettingsCommand, Result>(user).Handle(
            command,
            token =>
                new SaveValuationSettingsCommandHandler(db, user, TimeProvider.System, new TenantRatesVersion()).Handle(
                    command,
                    token
                ),
            CancellationToken.None
        );

    private static Task<Result> SaveScrapAsync(IApplicationDbContext db, ICurrentUser user, decimal pureFineness) =>
        SaveAsync(
            db,
            user,
            new SaveValuationSettingsCommand(
                [new FinenessRateDto(Purity, OurBuyFineness, Purity.GetFineness(), pureFineness)],
                [],
                [],
                [],
                []
            )
        );

    private async Task<Result> SaveCoinAsync(IApplicationDbContext db, ICurrentUser user, decimal pureGoldGrams)
    {
        var coinId = await CoinIdAsync();

        return await SaveAsync(
            db,
            user,
            new SaveValuationSettingsCommand(
                [],
                [new CoinRateInput(coinId, pureGoldGrams, pureGoldGrams, pureGoldGrams)],
                [],
                [],
                []
            )
        );
    }

    private async Task<decimal> PureFinenessAsync(ICurrentUser user)
    {
        await using var db = fixture.CreateContext(user);

        return (await RateSheets.Fresh(db, user).GoldAsync(CancellationToken.None))[Purity].PureFineness;
    }

    private async Task<decimal> BoardFinenessAsync(ICurrentUser user)
    {
        await using var db = fixture.CreateContext(user);

        var feed = new StubExchangeRateService(HasAltinTry);
        var valuer = new Valuer(RateSheets.Fresh(db, user), StubGoldCoinCatalog.Empty, new FineGramRates(feed));

        return (await valuer.DocumentBoardAsync(CancellationToken.None)).FineGramsPerUnitOf(ValuableRef.Gold(Purity))
            ?? throw new InvalidOperationException($"The board carries no çarpan for {Purity}.");
    }

    private async Task<decimal?> QuotedGramPriceAsync(ICurrentUser user)
    {
        await using var db = fixture.CreateContext(user);

        var valuation = new ValuationService(
            RateSheets.Fresh(db, user),
            new StubExchangeRateService(HasAltinTry),
            StubGoldCoinCatalog.Empty
        );

        var quote = await valuation.ValueAsync(
            ValuableRef.Gold(Purity),
            quantity: 1m,
            ValuationSide.Buy,
            DisplayCurrency.TRY,
            CancellationToken.None
        );

        return quote.Value.UnitPrice;
    }

    /// <summary>The seeded test coin's id — the catalog is global, so it is the same for both shops.</summary>
    private async Task<int> CoinIdAsync()
    {
        await using var db = fixture.CreateContext();

        return await db
            .GoldCoins.AsNoTracking()
            .Where(coin => coin.Code == CoinCode)
            .Select(coin => coin.Id)
            .SingleAsync();
    }

    /// <summary>Two shops, each counting and paying for 14K differently.</summary>
    /// <remarks>
    /// <para>Seeded through one context with <c>TenantId</c> stamped by hand. The fixture's tenant
    /// interceptor stamps only rows left at 0, and with the session's own shop — so the second shop's
    /// rows have to say whose they are, and the tenant filter is a read-side rule that does not stop a
    /// write.</para>
    ///
    /// <para>The rows are replaced rather than added to. Every test in this class seeds, the container
    /// is shared across the collection, and <c>(TenantId, Purity)</c> is unique — so the delete has to
    /// ignore the tenant filter, or it clears one shop's row and collides on the other's.</para>
    /// </remarks>
    private async Task SeedTwoShopsAsync()
    {
        await using var db = fixture.CreateContext();

        await db
            .TenantGoldRates.IgnoreQueryFilters()
            .Where(rate => rate.Purity == Purity)
            .ExecuteDeleteAsync(CancellationToken.None);

        db.TenantGoldRates.AddRange(
            Scrap(Us, OurBuyFineness, OurPureFineness),
            Scrap(TheOtherShop, TheirBuyFineness, TheirPureFineness)
        );

        // One coin in the global catalog, and a shop-specific çarpan for each shop. Without the pair
        // of rows "no shop reads no rows" would pass on an empty table and prove nothing about coins.
        var coinId = await db
            .GoldCoins.Where(coin => coin.Code == CoinCode)
            .Select(coin => (int?)coin.Id)
            .SingleOrDefaultAsync(CancellationToken.None);

        if (coinId is null)
        {
            var coin = new GoldCoin
            {
                Code = CoinCode,
                GramWeight = 1.7540m,
                Fineness = 0.916m,
                PureGoldGrams = CatalogCoinHas,
                DisplayOrder = 900,
            };

            db.GoldCoins.Add(coin);
            await db.SaveChangesAsync(CancellationToken.None);
            coinId = coin.Id;
        }

        await db
            .TenantCoinRates.IgnoreQueryFilters()
            .Where(rate => rate.GoldCoinId == coinId)
            .ExecuteDeleteAsync(CancellationToken.None);

        db.TenantCoinRates.AddRange(Coin(Us, coinId.Value, OurCoinHas), Coin(TheOtherShop, coinId.Value, TheirCoinHas));

        await db.SaveChangesAsync(CancellationToken.None);
    }

    private static TenantGoldRate Scrap(int tenantId, decimal buy, decimal pure) =>
        new()
        {
            TenantId = tenantId,
            Purity = Purity,
            BuyFineness = buy,
            SellFineness = Purity.GetFineness(),
            PureFineness = pure,
        };

    private static TenantCoinRate Coin(int tenantId, int goldCoinId, decimal pureGoldGrams) =>
        new()
        {
            TenantId = tenantId,
            GoldCoinId = goldCoinId,
            PureGoldGrams = pureGoldGrams,
            BuyPureGoldGrams = pureGoldGrams,
            SellPureGoldGrams = pureGoldGrams,
        };
}
