using KuyumSmart.Application.Common;
using KuyumSmart.Application.Common.Interfaces;
using KuyumSmart.Application.Common.Interfaces.Authentication;
using KuyumSmart.Application.Common.Interfaces.Services;
using KuyumSmart.Application.Common.Interfaces.Subscriptions;
using KuyumSmart.Application.Common.DTOs;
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
    public async Task AShopsScreen_ShowsItsShop_ItsChoices_AndItsPrices()
    {
        var (us, _, screenId) = await SeedAsync();

        var result = await AskAsync(FakeCurrentUser.OnTenant(us), screenId);

        Assert.True(result.IsSuccess, result.IsFailure ? result.Error.Code : null);
        var screen = result.Value;
        Assert.Equal(("Goldman", "Avcılar", "signed:logos/goldman.webp"), (screen.TenantName, screen.StoreName, screen.LogoUrl));
        Assert.Equal((PriceScreenTheme.Light, "Açığız"), (screen.Theme, screen.Announcement));
        var row = Assert.Single(screen.Rows);
        Assert.Equal(("BAR:24", 6_950m, 7_050m), (row.AssetKey, row.Buy, row.Sell));
        Assert.Equal(Now, screen.ServerTime);
    }

    /// <summary>A screen id in a cookie means nothing outside the shop that paired it.</summary>
    [RequiresDockerFact]
    public async Task AScreenIsOnlyEverReadInItsOwnShop()
    {
        var (_, theOtherShop, screenId) = await SeedAsync();

        var result = await AskAsync(FakeCurrentUser.OnTenant(theOtherShop), screenId);

        Assert.Equal("PriceScreen.Get.NotFound", result.Error.Code);
    }

    /// <summary>A shop down to its payment page does not keep a live board in its window.</summary>
    [RequiresDockerFact]
    public async Task APausedShopsScreen_ShowsNothing()
    {
        var (us, _, screenId) = await SeedAsync();

        var result = await AskAsync(FakeCurrentUser.OnTenant(us), screenId, AccessLevel.PaymentOnly);

        Assert.Equal("PriceScreen.Subscription.Inactive", result.Error.Code);
    }

    /// <summary>Read-only is a suspended shop that can still look — its screen still shows.</summary>
    [RequiresDockerFact]
    public async Task ASuspendedShopsScreen_StillShows()
    {
        var (us, _, screenId) = await SeedAsync();

        Assert.True((await AskAsync(FakeCurrentUser.OnTenant(us), screenId, AccessLevel.ReadOnly)).IsSuccess);
    }

    /// <summary>The admin screen's online badge reads this; the TV stamps it as it connects.</summary>
    [RequiresDockerFact]
    public async Task ATouch_StampsWhenTheScreenWasLastSeen_InItsOwnShopOnly()
    {
        var (us, theOtherShop, screenId) = await SeedAsync();

        await using (var db = fixture.CreateContext(FakeCurrentUser.OnTenant(theOtherShop)))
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

    private async Task<Result<PriceScreenDto>> AskAsync(
        ICurrentUser user,
        int screenId,
        AccessLevel access = AccessLevel.Full
    )
    {
        await using var db = fixture.CreateContext(user);
        var cache = new RecordingCache();

        var handler = new GetPriceScreenQueryHandler(
            new PriceScreenSheet(db, cache, user),
            new PriceScreenQuotes(
                new FixedValuation(),
                new PriceBoardCatalog(StubGoldCoinCatalog.Empty),
                new StubExchangeRateService(gramRate: 7_000m),
                cache,
                user
            ),
            new PrefixSigner(),
            new FixedSubscription(access),
            user,
            new FixedTimeProvider(Now)
        );

        return await handler.Handle(new GetPriceScreenQuery(screenId), CancellationToken.None);
    }

    /// <summary>Two shops, a store in the first, and one screen on it; the two shop ids and the screen's.</summary>
    private async Task<(int Us, int TheOtherShop, int ScreenId)> SeedAsync()
    {
        await using var db = fixture.CreateContext();

        await db.PriceScreens.IgnoreQueryFilters().ExecuteDeleteAsync();

        var us = new Tenant { Name = "Goldman", LogoImageKey = "logos/goldman.webp" };
        var theOtherShop = new Tenant { Name = "Silverman" };
        db.Tenants.AddRange(us, theOtherShop);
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
            VisibleAssets = ["BAR:24"],
        };
        db.PriceScreens.Add(screen);
        await db.SaveChangesAsync();

        return (us.Id, theOtherShop.Id, screen.Id);
    }

    private sealed class FixedValuation : IValuationService
    {
        public Task<Result<ValuationResult>> ValueAsync(
            ValuableRef asset,
            decimal quantity,
            ValuationSide side,
            DisplayCurrency currency,
            CancellationToken cancellationToken = default
        )
        {
            var price = side == ValuationSide.Buy ? 6_950m : 7_050m;
            return Task.FromResult(Result.Success(new ValuationResult(price, price, 0m, 7_000m)));
        }
    }

    private sealed class PrefixSigner : ICloudFrontSigningService
    {
        public ProductImageUrls GetSignedImageUrls(string imageKey) => throw new NotSupportedException();

        public string GetSignedUrl(string key) => $"signed:{key}";
    }

    private sealed class FixedSubscription(AccessLevel access) : ISubscriptionStatusService
    {
        public Task<SubscriptionStatusDto> GetStatusAsync(int tenantId, CancellationToken ct = default) =>
            Task.FromResult(new SubscriptionStatusDto { Status = SubscriptionStatus.Active, AccessLevel = access });

        public Task InvalidateCacheAsync(int tenantId, CancellationToken ct = default) => Task.CompletedTask;
    }
}
