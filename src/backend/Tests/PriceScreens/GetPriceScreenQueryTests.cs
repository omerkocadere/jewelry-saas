using KuyumSmart.Application.Common;
using KuyumSmart.Application.Common.DTOs;
using KuyumSmart.Application.Common.Interfaces;
using KuyumSmart.Application.Common.Interfaces.Authentication;
using KuyumSmart.Application.Common.Interfaces.Services;
using KuyumSmart.Application.Common.Interfaces.Subscriptions;
using KuyumSmart.Application.PriceScreens.Common;
using KuyumSmart.Application.PriceScreens.GetScreen;
using KuyumSmart.Application.PriceScreens.Touch;
using KuyumSmart.Application.Subscriptions.Common;
using KuyumSmart.Application.Valuables.Common;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.PriceScreens;
using KuyumSmart.Domain.Stores;
using KuyumSmart.Domain.Subscriptions;
using KuyumSmart.Domain.Tenants;
using KuyumSmart.Domain.Valuables;
using KuyumSmart.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;

namespace KuyumSmart.Tests.PriceScreens;

/// <summary>The one question a TV asks: what do I show?</summary>
[Collection(SqlServerCollection.Name)]
public class GetPriceScreenQueryTests(SqlServerFixture fixture)
{
    private static readonly DateTimeOffset Now = new(2026, 9, 28, 11, 0, 0, TimeSpan.Zero);

    [RequiresDockerFact]
    public async Task ATenantsScreen_ShowsItsTenant_ItsChoices_AndItsPrices()
    {
        var (us, _, screenId) = await SeedAsync();

        var result = await AskAsync(FakeCurrentUser.OnTenant(us), screenId);

        Assert.True(result.IsSuccess, result.IsFailure ? result.Error.Code : null);
        var screen = result.Value;
        Assert.Equal(
            ("Goldman", "Avcılar", "signed:logos/goldman.webp"),
            (screen.TenantName, screen.StoreName, screen.LogoUrl)
        );
        Assert.Equal((PriceScreenTheme.Light, "Açığız"), (screen.Theme, screen.Announcement));
        var row = Assert.Single(screen.Rows);
        Assert.Equal(("GOLD:24", 6_950m, 7_050m), (row.AssetKey, row.Buy, row.Sell));
        Assert.Equal(Now, screen.ServerTime);
    }

    /// <summary>A screen id in a cookie means nothing outside the tenant that paired it.</summary>
    [RequiresDockerFact]
    public async Task AScreenIsOnlyEverReadInItsOwnTenant()
    {
        var (_, theOtherTenant, screenId) = await SeedAsync();

        var result = await AskAsync(FakeCurrentUser.OnTenant(theOtherTenant), screenId);

        Assert.Equal("PriceScreen.Get.NotFound", result.Error.Code);
    }

    /// <summary>A tenant down to its payment page does not keep a live board in its window.</summary>
    [RequiresDockerFact]
    public async Task APausedTenantsScreen_ShowsNothing()
    {
        var (us, _, screenId) = await SeedAsync();

        var result = await AskAsync(FakeCurrentUser.OnTenant(us), screenId, AccessLevel.PaymentOnly);

        Assert.Equal("PriceScreen.Subscription.Inactive", result.Error.Code);
    }

    /// <summary>Read-only is a suspended tenant that can still look — its screen still shows.</summary>
    [RequiresDockerFact]
    public async Task ASuspendedTenantsScreen_StillShows()
    {
        var (us, _, screenId) = await SeedAsync();

        Assert.True((await AskAsync(FakeCurrentUser.OnTenant(us), screenId, AccessLevel.ReadOnly)).IsSuccess);
    }

    /// <summary>The admin screen's online badge reads this; the TV stamps it as it connects.</summary>
    [RequiresDockerFact]
    public async Task ATouch_StampsWhenTheScreenWasLastSeen_InItsOwnTenantOnly()
    {
        var (us, theOtherTenant, screenId) = await SeedAsync();

        await using (var db = fixture.CreateContext(FakeCurrentUser.OnTenant(theOtherTenant)))
            await new TouchPriceScreenCommandHandler(db, new FixedTimeProvider(Now)).Handle(
                new TouchPriceScreenCommand(screenId),
                CancellationToken.None
            );

        await using (var db = fixture.CreateContext(FakeCurrentUser.OnTenant(us)))
        {
            Assert.Null((await db.PriceScreens.SingleAsync(s => s.Id == screenId)).LastSeenAt);

            await new TouchPriceScreenCommandHandler(db, new FixedTimeProvider(Now)).Handle(
                new TouchPriceScreenCommand(screenId),
                CancellationToken.None
            );
        }

        await using var read = fixture.CreateContext(FakeCurrentUser.OnTenant(us));
        Assert.Equal(Now, (await read.PriceScreens.SingleAsync(s => s.Id == screenId)).LastSeenAt);
    }

    /// <summary>
    /// A board's settings are cached in two halves, and each edit must clear the half it changes: the
    /// tenant's for a logo or the currency notice (screens tag), the preferred currency (settings tag) or a
    /// rename (the platform's tenants tag); the screen's for its own edit or removal (screens tag) and a
    /// store rename (stores tag). A tag missing here is an edit the boards miss for ten minutes.
    /// </summary>
    [RequiresDockerFact]
    public async Task EveryEditThatChangesABoard_ClearsTheHalfItChanges()
    {
        var (us, _, screenId) = await SeedAsync();
        var user = FakeCurrentUser.OnTenant(us);
        await using var db = fixture.CreateContext(user);
        var cache = new RecordingCache();

        await new PriceScreenSheet(db, cache, new FixedSubscription(AccessLevel.Full), new PrefixUrlSigner()).ForAsync(
            screenId,
            CancellationToken.None
        );

        var tenant = cache
            .Writes.Single(write => write.Key.EndsWith($":{PriceScreenSheet.TenantHalfKey}", StringComparison.Ordinal))
            .Tags;
        var screen = cache
            .Writes.Single(write => write.Key.EndsWith($":price-screen:{screenId}", StringComparison.Ordinal))
            .Tags;
        Assert.Contains(CacheTags.ForTenant(us, CacheTags.PriceScreens), tenant);
        Assert.Contains(CacheTags.ForTenant(us, CacheTags.TenantSettings), tenant);
        Assert.Contains(CacheTags.Tenants, tenant);
        Assert.Contains(CacheTags.ForTenant(us, CacheTags.PriceScreens), screen);
        Assert.Contains(CacheTags.ForTenant(us, CacheTags.Stores), screen);
    }

    private async Task<Result<PriceScreenDto>> AskAsync(
        ICurrentUser user,
        int screenId,
        AccessLevel access = AccessLevel.Full
    )
    {
        await using var db = fixture.CreateContext(user);
        var cache = new RecordingCache();

        var handler = new GetPriceScreenQueryHandler(
            new PriceScreenSheet(db, cache, new FixedSubscription(access), new PrefixUrlSigner()),
            new PriceScreenQuotes(
                new FixedValuation(),
                new PriceScreenCatalog(new PriceBoardCatalog(StubGoldCoinCatalog.Empty)),
                new StubExchangeRateService(gramRate: 7_000m),
                cache,
                TestDataScope.Of(user),
                new TenantRatesVersion()
            ),
            new FixedTimeProvider(Now)
        );

        return await handler.Handle(new GetPriceScreenQuery(screenId), CancellationToken.None);
    }

    /// <summary>Two tenants, a store in the first, and one screen on it; the two tenant ids and the screen's.</summary>
    private async Task<(int Us, int TheOtherTenant, int ScreenId)> SeedAsync()
    {
        await using var db = fixture.CreateContext();

        await db.PriceScreens.IgnoreQueryFilters().ExecuteDeleteAsync();

        var us = new Tenant { Name = "Goldman", LogoImageKey = "logos/goldman.webp" };
        var theOtherTenant = new Tenant { Name = "Silverman" };
        db.Tenants.AddRange(us, theOtherTenant);
        await db.SaveChangesAsync();

        db.TenantSettings.Add(new TenantSettings { TenantId = us.Id });
        var store = new Store { TenantId = us.Id, Name = "Avcılar" };
        db.Stores.Add(store);
        await db.SaveChangesAsync();

        var screen = new PriceScreen
        {
            TenantId = us.Id,
            StoreId = store.Id,
            Name = "Vitrin TV",
            Theme = PriceScreenTheme.Light,
            Announcement = "Açığız",
            VisibleAssets = ["GOLD:24"],
        };
        db.PriceScreens.Add(screen);
        await db.SaveChangesAsync();

        return (us.Id, theOtherTenant.Id, screen.Id);
    }
}
