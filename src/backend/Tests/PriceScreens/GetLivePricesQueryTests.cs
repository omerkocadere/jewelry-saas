using KuyumSmart.Application.Common;
using KuyumSmart.Application.Common.Interfaces.Authentication;
using KuyumSmart.Application.Common.Interfaces.Subscriptions;
using KuyumSmart.Application.PriceScreens.Common;
using KuyumSmart.Application.PriceScreens.GetLivePrices;
using KuyumSmart.Application.Subscriptions.Common;
using KuyumSmart.Application.Valuables.Common;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.PriceScreens;
using KuyumSmart.Domain.Subscriptions;
using KuyumSmart.Domain.Tenants;
using KuyumSmart.Domain.Valuables;
using KuyumSmart.Tests.TestSupport;

namespace KuyumSmart.Tests.PriceScreens;

/// <summary>The tenant's own people, in the app: the board with no TV and no screen behind it.</summary>
[Collection(SqlServerCollection.Name)]
public class GetLivePricesQueryTests(SqlServerFixture fixture)
{
    private static readonly DateTimeOffset Now = new(2026, 9, 29, 11, 0, 0, TimeSpan.Zero);

    /// <summary>
    /// No screen chooses the lines, so the board shows the ones a new screen would: has, gram altın, 22 and 14
    /// ayar, silver — and not the karats and coins a TV has to tick on purpose.
    /// </summary>
    [RequiresDockerFact]
    public async Task TheTenantsPeople_SeeTheLinesANewScreenShows()
    {
        var (us, _) = await SeedAsync(currencies: false);

        var board = await AskAsync(FakeCurrentUser.OnTenant(us));

        var keys = board.Rows.Select(row => row.AssetKey).ToList();
        Assert.Equal([PriceScreenLines.PureGoldKey, "GOLD:24", "GOLD:22", "GOLD:14", "SBAR:999"], keys);
        Assert.All(board.Rows, row => Assert.Equal((FixedValuation.Buy, FixedValuation.Sell), (row.Buy, row.Sell)));
    }

    [RequiresDockerFact]
    public async Task TheTenant_IsNamedAndBranded_ButNoBranchIsClaimed()
    {
        var (us, _) = await SeedAsync(currencies: false);

        var board = await AskAsync(FakeCurrentUser.OnTenant(us));

        Assert.Equal(
            ("Goldman", null, "signed:logos/goldman.webp"),
            (board.TenantName, board.StoreName, board.LogoUrl)
        );
        Assert.Equal(Now, board.ServerTime);
    }

    /// <summary>The notice the owner accepts for a TV is the same notice here.</summary>
    [RequiresDockerFact]
    public async Task TheNotes_WaitForTheCurrencyNotice()
    {
        var (without, with) = await SeedAsync(currencies: false, otherTenantCurrencies: true);

        var hidden = await AskAsync(FakeCurrentUser.OnTenant(without));
        var shown = await AskAsync(FakeCurrentUser.OnTenant(with));

        Assert.DoesNotContain(hidden.Rows, row => row.Kind == PriceScreenLineKind.Cash);
        Assert.Contains(shown.Rows, row => row.AssetKey == "CASH:USD");
        Assert.DoesNotContain(shown.Rows, row => row.AssetKey == "CASH:TRY");
    }

    /// <summary>Two tenants, one cache: each reads its own board.</summary>
    [RequiresDockerFact]
    public async Task EachTenant_ReadsItsOwnBoard()
    {
        var (us, theOtherTenant) = await SeedAsync(currencies: false);
        var cache = new RecordingCache();

        var ours = await AskAsync(FakeCurrentUser.OnTenant(us), cache);
        var theirs = await AskAsync(FakeCurrentUser.OnTenant(theOtherTenant), cache);

        Assert.Equal(("Goldman", "Silverman"), (ours.TenantName, theirs.TenantName));
    }

    /// <summary>
    /// A tenant that drops to its payment page mid-stream stops getting prices on the next tick, as its TV
    /// does — the gate at the door only ever saw the moment the page connected.
    /// </summary>
    [RequiresDockerFact]
    public async Task ATenantDownToItsPaymentPage_GetsNoPrices()
    {
        var (us, _) = await SeedAsync(currencies: false);

        var result = await AnswerAsync(FakeCurrentUser.OnTenant(us), access: AccessLevel.PaymentOnly);

        Assert.Equal("PriceScreen.Subscription.Inactive", result.Error.Code);
    }

    [RequiresDockerFact]
    public async Task ASuspendedTenant_StillSeesItsPrices()
    {
        var (us, _) = await SeedAsync(currencies: false);

        Assert.True((await AnswerAsync(FakeCurrentUser.OnTenant(us), access: AccessLevel.ReadOnly)).IsSuccess);
    }

    private async Task<PriceScreenDto> AskAsync(ICurrentUser user, RecordingCache? cache = null)
    {
        var result = await AnswerAsync(user, cache);

        Assert.True(result.IsSuccess, result.IsFailure ? result.Error.Code : null);
        return result.Value;
    }

    private async Task<Result<PriceScreenDto>> AnswerAsync(
        ICurrentUser user,
        RecordingCache? cache = null,
        AccessLevel access = AccessLevel.Full
    )
    {
        await using var db = fixture.CreateContext(user);
        cache ??= new RecordingCache();

        var handler = new GetLivePricesQueryHandler(
            new PriceScreenSheet(db, cache, new FixedSubscription(access), new PrefixUrlSigner()),
            new PriceScreenQuotes(
                new FixedValuation(),
                new PriceScreenCatalog(new PriceBoardCatalog(StubGoldCoinCatalog.Empty)),
                new StubExchangeRateService(gramRate: 7_000m),
                cache,
                TestDataScope.Of(user),
                new TenantRatesVersion()
            ),
            StubGoldCoinCatalog.Empty,
            new FixedTimeProvider(Now)
        );

        return await handler.Handle(new GetLivePricesQuery(), CancellationToken.None);
    }

    /// <summary>Two tenants, the first with a logo; each with its own notice accepted or not.</summary>
    private async Task<(int Us, int TheOtherTenant)> SeedAsync(bool currencies, bool otherTenantCurrencies = false)
    {
        await using var db = fixture.CreateContext();

        var us = new Tenant { Name = "Goldman", LogoImageKey = "logos/goldman.webp" };
        var theOtherTenant = new Tenant { Name = "Silverman" };
        db.Tenants.AddRange(us, theOtherTenant);
        await db.SaveChangesAsync();

        db.TenantSettings.AddRange(
            new TenantSettings { TenantId = us.Id, ShowCurrenciesOnPriceScreens = currencies },
            new TenantSettings { TenantId = theOtherTenant.Id, ShowCurrenciesOnPriceScreens = otherTenantCurrencies }
        );
        await db.SaveChangesAsync();

        return (us.Id, theOtherTenant.Id);
    }
}
