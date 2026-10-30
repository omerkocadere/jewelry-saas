using FluentValidation.TestHelper;
using KuyumSmart.Application.Common.Interfaces.Authentication;
using KuyumSmart.Application.PriceScreens.Common;
using KuyumSmart.Application.PriceScreens.Delete;
using KuyumSmart.Application.PriceScreens.GetScreens;
using KuyumSmart.Application.PriceScreens.Pair;
using KuyumSmart.Application.PriceScreens.Update;
using KuyumSmart.Application.Stores.DeleteStore;
using KuyumSmart.Application.Valuables.Common;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.PriceScreens;
using KuyumSmart.Domain.Stores;
using KuyumSmart.Domain.Subscriptions;
using KuyumSmart.Domain.Tenants;
using KuyumSmart.Infrastructure.Services.PriceScreens;
using KuyumSmart.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;

namespace KuyumSmart.Tests.PriceScreens;

/// <summary>The shop admin's side: pair a TV, change what it shows, take it down.</summary>
[Collection(SqlServerCollection.Name)]
public class PriceScreenAdminTests(SqlServerFixture fixture)
{
    private readonly PriceScreenPairings _pairings = new(TimeProvider.System);

    [RequiresDockerFact]
    public async Task APhoneClaimsAPendingCode_AndTheTvLearnsItsScreen()
    {
        var shop = await SeedAsync();
        var ticket = _pairings.Open()!;

        var result = await PairAsync(shop.Admin, ticket.Code, shop.StoreId);

        Assert.True(result.IsSuccess, result.IsFailure ? result.Error.Code : null);
        var poll = _pairings.Poll(ticket.Code, ticket.Secret);
        Assert.Equal(new PairedScreen(shop.Us, shop.StoreId, result.Value), poll?.Screen);

        await using var db = fixture.CreateContext(shop.Admin);
        var screen = await db.PriceScreens.SingleAsync(s => s.Id == result.Value);
        Assert.Equal(("Vitrin TV", PriceScreenTheme.Dark), (screen.Name, screen.Theme));
        Assert.Contains("GOLD:24", screen.VisibleAssets);
    }

    [RequiresDockerFact]
    public async Task AnUnknownCode_CreatesNoScreen()
    {
        var shop = await SeedAsync();

        var result = await PairAsync(shop.Admin, "123456", shop.StoreId);

        Assert.Equal("PriceScreen.Pair.CodeNotFound", result.Error.Code);
        await using var db = fixture.CreateContext(shop.Admin);
        Assert.False(await db.PriceScreens.AnyAsync());
    }

    /// <summary>A screen hangs in one of the admin's own stores, never the shop next door's.</summary>
    [RequiresDockerFact]
    public async Task AnotherShopsStore_IsRefused_AndTheCodeStillWaits()
    {
        var shop = await SeedAsync();
        var ticket = _pairings.Open()!;

        var result = await PairAsync(shop.Admin, ticket.Code, shop.TheirStoreId);

        Assert.Equal("Store.Get.NotFound", result.Error.Code);
        Assert.True(_pairings.IsPending(ticket.Code));
    }

    [RequiresDockerFact]
    public async Task AnEdit_ChangesWhatTheScreenShows()
    {
        var shop = await SeedAsync();
        var id = await PairedScreenAsync(shop);

        await using (var db = fixture.CreateContext(shop.Admin))
        {
            var result = await new UpdatePriceScreenCommandHandler(db).Handle(
                new UpdatePriceScreenCommand(
                    id,
                    "Kasa arkası",
                    shop.StoreId,
                    PriceScreenTheme.Light,
                    "  Açığız  ",
                    ["GOLD:22", "GOLD:22", "GOLD:24"]
                ),
                CancellationToken.None
            );
            Assert.True(result.IsSuccess);
        }

        await using var read = fixture.CreateContext(shop.Admin);
        var screen = await read.PriceScreens.SingleAsync(s => s.Id == id);
        Assert.Equal(
            ("Kasa arkası", PriceScreenTheme.Light, "Açığız"),
            (screen.Name, screen.Theme, screen.Announcement)
        );
        Assert.Equal(["GOLD:22", "GOLD:24"], screen.VisibleAssets);
    }

    [RequiresDockerFact]
    public async Task AnEmptyAnnouncement_Clears()
    {
        var shop = await SeedAsync();
        var id = await PairedScreenAsync(shop);

        await using (var db = fixture.CreateContext(shop.Admin))
            await new UpdatePriceScreenCommandHandler(db).Handle(
                new UpdatePriceScreenCommand(id, "Vitrin TV", shop.StoreId, PriceScreenTheme.Dark, "   ", ["GOLD:24"]),
                CancellationToken.None
            );

        await using var read = fixture.CreateContext(shop.Admin);
        Assert.Null((await read.PriceScreens.SingleAsync(s => s.Id == id)).Announcement);
    }

    [RequiresDockerFact]
    public async Task AnotherShopsScreen_CannotBeEditedOrRemoved()
    {
        var shop = await SeedAsync();
        var id = await PairedScreenAsync(shop);
        var stranger = FakeCurrentUser.OnTenant(shop.TheOtherShop);

        await using var db = fixture.CreateContext(stranger);
        var edit = await new UpdatePriceScreenCommandHandler(db).Handle(
            new UpdatePriceScreenCommand(id, "x", shop.TheirStoreId, PriceScreenTheme.Dark, null, []),
            CancellationToken.None
        );
        var remove = await new DeletePriceScreenCommandHandler(db).Handle(
            new DeletePriceScreenCommand(id),
            CancellationToken.None
        );

        Assert.Equal("PriceScreen.Get.NotFound", edit.Error.Code);
        Assert.Equal("PriceScreen.Get.NotFound", remove.Error.Code);
    }

    [RequiresDockerFact]
    public async Task Removing_TakesTheScreenDown()
    {
        var shop = await SeedAsync();
        var id = await PairedScreenAsync(shop);

        await using (var db = fixture.CreateContext(shop.Admin))
            Assert.True(
                (
                    await new DeletePriceScreenCommandHandler(db).Handle(
                        new DeletePriceScreenCommand(id),
                        CancellationToken.None
                    )
                ).IsSuccess
            );

        await using var read = fixture.CreateContext(shop.Admin);
        Assert.False(await read.PriceScreens.AnyAsync(s => s.Id == id));
    }

    /// <summary>A deleted store's TV has nothing to hang in; it goes back to its pairing code.</summary>
    [RequiresDockerFact]
    public async Task DeletingAStore_TakesItsScreensDown()
    {
        var shop = await SeedAsync();
        var id = await PairedScreenAsync(shop);

        await using (var db = fixture.CreateContext(shop.Admin))
            Assert.True(
                (
                    await new DeleteStoreCommandHandler(db, shop.Admin).Handle(
                        new DeleteStoreCommand(shop.StoreId),
                        CancellationToken.None
                    )
                ).IsSuccess
            );

        await using var read = fixture.CreateContext();
        Assert.False(await read.PriceScreens.IgnoreQueryFilters().AnyAsync(s => s.Id == id));
    }

    /// <summary>
    /// A deleted shop reaches its stores only through the soft-delete cascade — no store's own delete runs —
    /// so the cascade is where their screens go too, or every TV of a deleted shop stays a row forever. The
    /// platform deletes a shop, so the platform's scope runs the cascade.
    /// </summary>
    [RequiresDockerFact]
    public async Task DeletingAShop_TakesItsScreensDown()
    {
        var shop = await SeedAsync();
        var id = await PairedScreenAsync(shop);

        await using (var db = fixture.CreateContext(FakeCurrentUser.SuperAdmin()))
        {
            db.Tenants.Remove(await db.Tenants.SingleAsync(t => t.Id == shop.Us));
            await db.SaveChangesAsync();
        }

        await using var read = fixture.CreateContext();
        Assert.False(await read.PriceScreens.IgnoreQueryFilters().AnyAsync(s => s.Id == id));
    }

    [RequiresDockerFact]
    public async Task TheList_ShowsThisShopsScreens_TheLogo_AndWhatAScreenCanShow()
    {
        var shop = await SeedAsync();
        var id = await PairedScreenAsync(shop);

        var list = await ListAsync(shop, TimeProvider.System);

        var screen = Assert.Single(list.Screens);
        Assert.Equal((id, "Vitrin TV", "Avcılar"), (screen.Id, screen.Name, screen.StoreName));
        Assert.Equal("signed:logos/goldman.webp", list.LogoUrl);
        Assert.Contains(list.Assets, asset => asset.AssetKey == "CASH:USD");
        Assert.DoesNotContain(list.Assets, asset => asset.AssetKey == "CASH:TRY");

        // Has heads the checklist as it heads a board.
        Assert.Equal(
            (PriceScreenLines.PureGoldKey, PriceScreenLineKind.PureGold),
            (list.Assets[0].AssetKey, list.Assets[0].Kind)
        );
    }

    /// <summary>
    /// The checklist offers only what the shop's boards can draw, by the board's own rule: a dollar shop's
    /// board draws no notes at all, so none is offered — not only its own currency.
    /// </summary>
    [RequiresDockerFact]
    public async Task TheChecklist_OfAShopThatPricesInDollars_OffersNoNotes()
    {
        var shop = await SeedAsync();
        await using (var db = fixture.CreateContext())
            await db
                .TenantSettings.IgnoreQueryFilters()
                .Where(s => s.TenantId == shop.Us)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.PreferredCurrency, DisplayCurrency.USD));

        var list = await ListAsync(shop, TimeProvider.System);

        Assert.DoesNotContain(list.Assets, asset => asset.Kind == PriceScreenLineKind.Cash);
        Assert.Contains(list.Assets, asset => asset.AssetKey == PriceScreenLines.PureGoldKey);
    }

    /// <summary>
    /// A coin taken out of trade after a screen chose it is no line any more: the list leaves it out, so the
    /// edit dialog cannot send it back and have its save refused. A line the catalog still has stays, drawn
    /// today or not.
    /// </summary>
    [RequiresDockerFact]
    public async Task TheList_LeavesOutALineTheCatalogNoLongerHas()
    {
        var shop = await SeedAsync();
        var id = await PairedScreenAsync(shop);

        await using (var db = fixture.CreateContext(shop.Admin))
        {
            var screen = await db.PriceScreens.SingleAsync(s => s.Id == id);
            screen.VisibleAssets = ["GOLD:24", "COIN:999", "CASH:USD"];
            await db.SaveChangesAsync();
        }

        var listed = Assert.Single((await ListAsync(shop, TimeProvider.System)).Screens);

        Assert.Equal(["GOLD:24", "CASH:USD"], listed.VisibleAssets);
    }

    /// <summary>
    /// An open stream touches its screen every minute, so a screen seen two minutes ago is still
    /// on — judged by the server's clock, not the phone's, and next to the interval it depends on.
    /// </summary>
    [RequiresDockerFact]
    public async Task TheList_SaysWhichScreensAreConnected()
    {
        var shop = await SeedAsync();
        var now = new DateTimeOffset(2026, 9, 28, 11, 0, 0, TimeSpan.Zero);
        var (on, justOff, never) = (
            await PairedScreenAsync(shop),
            await PairedScreenAsync(shop),
            await PairedScreenAsync(shop)
        );

        await using (var db = fixture.CreateContext(shop.Admin))
        {
            await db
                .PriceScreens.Where(s => s.Id == on)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.LastSeenAt, now.AddMinutes(-1.5)));
            await db
                .PriceScreens.Where(s => s.Id == justOff)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.LastSeenAt, now.AddMinutes(-2.5)));
        }

        var online = (await ListAsync(shop, new ManualTimeProvider(now))).Screens.ToDictionary(
            s => s.Id,
            s => s.IsOnline
        );

        Assert.True(online[on]);
        Assert.False(online[justOff]);
        Assert.False(online[never]);
    }

    [Fact]
    public async Task AnEdit_ThatNamesSomethingNoBoardQuotes_IsRefused()
    {
        var validator = new UpdatePriceScreenCommandValidator(
            new FakeLocalizer(),
            new PriceScreenCatalog(new PriceBoardCatalog(StubGoldCoinCatalog.Empty))
        );

        var result = await validator.TestValidateAsync(
            new UpdatePriceScreenCommand(1, "Vitrin", 1, PriceScreenTheme.Dark, null, ["GOLD:24", "BAR:18", "COIN:999"])
        );

        var unknown = result.Errors.Where(e => e.ErrorMessage == "PriceScreen.Update.UnknownAsset").ToList();
        Assert.Equal(2, unknown.Count);
        // Each at its own index, so the dialog can mark the line it came from.
        Assert.All(unknown, e => Assert.Matches(@"^VisibleAssets\[[12]\]$", e.PropertyName));
    }

    /// <summary>The has line is not a valuable, but it is a line a board can carry, and an edit may keep it.</summary>
    [Fact]
    public async Task AnEdit_ThatKeepsTheHasLine_IsAccepted()
    {
        var validator = new UpdatePriceScreenCommandValidator(
            new FakeLocalizer(),
            new PriceScreenCatalog(new PriceBoardCatalog(StubGoldCoinCatalog.Empty))
        );

        var result = await validator.TestValidateAsync(
            new UpdatePriceScreenCommand(
                1,
                "Vitrin",
                1,
                PriceScreenTheme.Dark,
                null,
                [PriceScreenLines.PureGoldKey, "GOLD:24"]
            )
        );

        result.ShouldNotHaveAnyValidationErrors();
    }

    [Fact]
    public async Task AnAnnouncementLongerThanAScreenCanRun_IsRefused()
    {
        var validator = new UpdatePriceScreenCommandValidator(
            new FakeLocalizer(),
            new PriceScreenCatalog(new PriceBoardCatalog(StubGoldCoinCatalog.Empty))
        );

        var result = await validator.TestValidateAsync(
            new UpdatePriceScreenCommand(1, "Vitrin", 1, PriceScreenTheme.Dark, new string('a', 281), ["GOLD:24"])
        );

        result.ShouldHaveValidationErrorFor(x => x.Announcement);
    }

    private sealed record Shop(int Us, int TheOtherShop, int StoreId, int TheirStoreId, ICurrentUser Admin);

    private async Task<Result<int>> PairAsync(ICurrentUser admin, string code, int storeId)
    {
        await using var db = fixture.CreateContext(admin);
        return await new PairPriceScreenCommandHandler(db, _pairings, StubGoldCoinCatalog.Empty, admin).Handle(
            new PairPriceScreenCommand(code, storeId, "Vitrin TV"),
            CancellationToken.None
        );
    }

    private async Task<int> PairedScreenAsync(Shop shop) =>
        (await PairAsync(shop.Admin, _pairings.Open()!.Code, shop.StoreId)).Value;

    private async Task<PriceScreenListDto> ListAsync(Shop shop, TimeProvider time)
    {
        await using var db = fixture.CreateContext(shop.Admin);
        return (
            await new GetPriceScreensQueryHandler(
                db,
                new PriceScreenCatalog(new PriceBoardCatalog(StubGoldCoinCatalog.Empty)),
                new PriceScreenSheet(
                    db,
                    new RecordingCache(),
                    shop.Admin,
                    new FixedSubscription(AccessLevel.Full),
                    new PrefixUrlSigner()
                ),
                time
            ).Handle(new GetPriceScreensQuery(), CancellationToken.None)
        ).Value;
    }

    private async Task<Shop> SeedAsync()
    {
        await using var db = fixture.CreateContext();
        await db.PriceScreens.IgnoreQueryFilters().ExecuteDeleteAsync();

        var us = new Tenant { Name = "Goldman", LogoImageKey = "logos/goldman.webp" };
        var theOtherShop = new Tenant { Name = "Silverman" };
        db.Tenants.AddRange(us, theOtherShop);
        await db.SaveChangesAsync();

        db.TenantSettings.Add(new TenantSettings { TenantId = us.Id });
        var store = new Store { TenantId = us.Id, Name = "Avcılar" };
        var theirStore = new Store { TenantId = theOtherShop.Id, Name = "Kadıköy" };
        db.Stores.AddRange(store, theirStore);
        await db.SaveChangesAsync();

        return new Shop(us.Id, theOtherShop.Id, store.Id, theirStore.Id, FakeCurrentUser.OnTenant(us.Id));
    }
}
