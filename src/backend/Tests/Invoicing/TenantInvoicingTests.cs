using KuyumSmart.Application.Common.Interfaces.Security;
using KuyumSmart.Application.Common.Options;
using KuyumSmart.Application.Invoicing.Common;
using KuyumSmart.Application.TenantInvoicing.ChangeMode;
using KuyumSmart.Application.TenantInvoicing.Common;
using KuyumSmart.Application.TenantInvoicing.Get;
using KuyumSmart.Application.TenantInvoicing.RemovePayFlexAccount;
using KuyumSmart.Application.TenantInvoicing.SavePayFlexAccount;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.Invoicing;
using KuyumSmart.Domain.Subscriptions;
using KuyumSmart.Domain.Tenants;
using KuyumSmart.Infrastructure.Data;
using KuyumSmart.Infrastructure.Services.Invoicing;
using KuyumSmart.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using static KuyumSmart.Tests.Invoicing.InvoicingTestData;

namespace KuyumSmart.Tests.Invoicing;

/// <summary>
/// A platform admin setting up another shop's PayFlex account and mode. The rule that matters most: the admin belongs to
/// no shop, so the tenant filter does not narrow what they read — and a handler that leaned on it would change whichever
/// shop's row came first. Every case here is two shops, and the one that was not named must come out as it went in.
/// </summary>
/// <remarks>
/// <b>Against a real server</b>, because what is under test is which row a query finds and which shop a new row is
/// stamped with — the filter, the unique index and the interceptor — none of which an in-memory provider has.
/// </remarks>
[Collection(SqlServerCollection.Name)]
public class TenantInvoicingTests(SqlServerFixture fixture)
{
    private static readonly ISecretProtector Protector = TestSecretProtector.Instance;

    private const TenantModules Both = TenantModules.Core | TenantModules.Marketplace;

    private sealed class NoChannel : IChannelInvoiceRecorder
    {
        public Task<Result> RecordAsync(InvoicingSettings settings, Invoice invoice, PayFlexCredentials credentials, CancellationToken cancellationToken) =>
            Task.FromResult(Result.Success());
    }

    private static InvoiceIssuer Issuer(ApplicationDbContext db, FakePayFlex payFlex, bool allowLive) =>
        new(
            db,
            payFlex,
            new NoChannel(),
            Protector,
            new SqlInvoiceLock(db),
            Microsoft.Extensions.Options.Options.Create(new InvoicingOptions { AllowLive = allowLive }),
            new FixedTimeProvider(Now),
            NullLogger<InvoiceIssuer>.Instance
        );

    private static TenantInvoicingService Service(ApplicationDbContext db, bool allowLive = false, TenantModules modules = Both) =>
        new(
            db,
            new InvoicingSettingsService(
                db,
                Protector,
                Microsoft.Extensions.Options.Options.Create(new InvoicingOptions { AllowLive = allowLive })
            ),
            new FixedSubscription(AccessLevel.Full, modules: modules)
        );

    private static SaveTenantPayFlexAccountCommandHandler Saver(
        ApplicationDbContext db,
        FakePayFlex payFlex,
        bool allowLive = false,
        TenantModules modules = Both
    ) => new(Service(db, allowLive, modules), Issuer(db, payFlex, allowLive), payFlex, Protector, new FixedTimeProvider(Now));

    private static SaveTenantPayFlexAccountCommand Save(int tenantId, PayFlexEnvironment environment = PayFlexEnvironment.Test) =>
        new(tenantId, environment, 1000, "DevTest", "s3cret", "ARI", "KGA", "KGF", "defaultgb");

    /// <summary>A shop with the settings its owner would have saved — the seller and the rule, in the demo.</summary>
    private static async Task<Tenant> ShopAsync(ApplicationDbContext db, string name, bool withSettings = true)
    {
        var shop = new Tenant { Name = name };
        db.Tenants.Add(shop);
        await db.SaveChangesAsync();

        if (withSettings)
        {
            var settings = Settings();
            settings.TenantId = shop.Id;
            db.InvoicingSettings.Add(settings);
            await db.SaveChangesAsync();
        }

        return shop;
    }

    private static Task<InvoicingSettings> RowOfAsync(ApplicationDbContext db, int tenantId) =>
        db.InvoicingSettings.AsNoTracking().SingleAsync(s => s.TenantId == tenantId);

    [RequiresDockerFact]
    public async Task SavingTheAccount_ChangesTheNamedShopAndNoOtherOne()
    {
        await using var db = fixture.CreateContext(FakeCurrentUser.SuperAdmin());
        await using var transaction = await db.Database.BeginTransactionAsync();
        var named = await ShopAsync(db, "Goldman");
        var other = await ShopAsync(db, "Silverman");

        var saved = await Saver(db, new FakePayFlex()).Handle(Save(named.Id), CancellationToken.None);

        Assert.True(saved.IsSuccess);
        Assert.Equal(1000, saved.Value.PayFlexAccount!.InstitutionId);
        Assert.Equal("DevTest", (await RowOfAsync(db, named.Id)).PayFlexAccount!.Username);
        Assert.Null((await RowOfAsync(db, other.Id)).PayFlexAccount);
    }

    [RequiresDockerFact]
    public async Task AShopThatNeverSavedAnySettings_GetsARowOfItsOwn_NotOneBelongingToNoShop()
    {
        // The interceptor that stamps a new row with the session's shop has none to stamp for a platform admin.
        await using var db = fixture.CreateContext(FakeCurrentUser.SuperAdmin());
        await using var transaction = await db.Database.BeginTransactionAsync();
        var shop = await ShopAsync(db, "Goldman", withSettings: false);

        var saved = await Saver(db, new FakePayFlex()).Handle(Save(shop.Id), CancellationToken.None);

        Assert.True(saved.IsSuccess);
        Assert.NotNull((await RowOfAsync(db, shop.Id)).PayFlexAccount);
        Assert.False(await db.InvoicingSettings.AsNoTracking().AnyAsync(s => s.TenantId == 0));
    }

    [RequiresDockerFact]
    public async Task ThePassword_IsSealedForTheShopItBelongsTo_AndOpensForNoOther()
    {
        await using var db = fixture.CreateContext(FakeCurrentUser.SuperAdmin());
        await using var transaction = await db.Database.BeginTransactionAsync();
        var shop = await ShopAsync(db, "Goldman");
        var other = await ShopAsync(db, "Silverman");

        await Saver(db, new FakePayFlex()).Handle(Save(shop.Id), CancellationToken.None);

        var sealedPassword = (await RowOfAsync(db, shop.Id)).PayFlexProtectedPassword!;
        Assert.True(Protector.TryUnprotect(sealedPassword, InvoicingSettings.SecretPurpose(shop.Id), out var opened));
        Assert.Equal("s3cret", opened);
        Assert.False(Protector.TryUnprotect(sealedPassword, InvoicingSettings.SecretPurpose(other.Id), out _));
    }

    [RequiresDockerFact]
    public async Task AnUnknownShop_IsNotFound_AndPayFlexIsNeverAskedForItsAccount()
    {
        await using var db = fixture.CreateContext(FakeCurrentUser.SuperAdmin());
        await using var transaction = await db.Database.BeginTransactionAsync();
        var payFlex = new FakePayFlex();

        var saved = await Saver(db, payFlex).Handle(Save(int.MaxValue), CancellationToken.None);

        Assert.Equal(TenantErrors.NotFound, saved.Error);
        Assert.Empty(payFlex.Verified);
        Assert.False(await db.InvoicingSettings.AsNoTracking().AnyAsync(s => s.TenantId == int.MaxValue));
    }

    [RequiresDockerFact]
    public async Task AnAccountPayFlexRefuses_IsNotSaved_AndTheOneThereStays()
    {
        await using var db = fixture.CreateContext(FakeCurrentUser.SuperAdmin());
        await using var transaction = await db.Database.BeginTransactionAsync();
        var shop = await ShopAsync(db, "Goldman");
        var payFlex = new FakePayFlex();
        await Saver(db, payFlex).Handle(Save(shop.Id), CancellationToken.None);

        payFlex.VerifyAnswer = Result.Failure(InvoicingErrors.PayFlexInvalidCredentials);
        var typo = await Saver(db, payFlex).Handle(Save(shop.Id) with { Username = "DevTset" }, CancellationToken.None);

        Assert.Equal(InvoicingErrors.PayFlexInvalidCredentials, typo.Error);
        Assert.Equal("DevTest", (await RowOfAsync(db, shop.Id)).PayFlexAccount!.Username);
    }

    [RequiresDockerFact]
    public async Task ALiveAccount_IsRefusedOnAServerThatDoesNotIssueLiveInvoices_WithoutAskingPayFlex()
    {
        await using var db = fixture.CreateContext(FakeCurrentUser.SuperAdmin());
        await using var transaction = await db.Database.BeginTransactionAsync();
        var shop = await ShopAsync(db, "Goldman");
        var payFlex = new FakePayFlex();

        var saved = await Saver(db, payFlex, allowLive: false).Handle(Save(shop.Id, PayFlexEnvironment.Live), CancellationToken.None);

        Assert.Equal(InvoicingErrors.LiveLocked, saved.Error);
        Assert.Empty(payFlex.Verified);
        Assert.Null((await RowOfAsync(db, shop.Id)).PayFlexAccount);
    }

    [RequiresDockerFact]
    public async Task ALiveAccount_IsSaved_WhereTheServerIssuesLiveInvoices()
    {
        await using var db = fixture.CreateContext(FakeCurrentUser.SuperAdmin());
        await using var transaction = await db.Database.BeginTransactionAsync();
        var shop = await ShopAsync(db, "Goldman");

        var saved = await Saver(db, new FakePayFlex(), allowLive: true).Handle(Save(shop.Id, PayFlexEnvironment.Live), CancellationToken.None);

        Assert.True(saved.IsSuccess);
        Assert.Equal(PayFlexEnvironment.Live, saved.Value.PayFlexAccount!.Environment);
    }

    [RequiresDockerFact]
    public async Task ChangingTheMode_MovesTheNamedShopAndSwitchesItsAutomaticRunOff()
    {
        await using var db = fixture.CreateContext(FakeCurrentUser.SuperAdmin());
        await using var transaction = await db.Database.BeginTransactionAsync();
        var named = await ShopAsync(db, "Goldman");
        var other = await ShopAsync(db, "Silverman");
        await Saver(db, new FakePayFlex()).Handle(Save(named.Id), CancellationToken.None);
        await Service(db).ChangeAsync(named.Id, s => s.SetAutoIssue(true, Now), CancellationToken.None);

        var moved = await new ChangeTenantInvoicingModeCommandHandler(Service(db), Issuer(db, new FakePayFlex(), allowLive: false))
            .Handle(new ChangeTenantInvoicingModeCommand(named.Id, InvoicingMode.PayFlexTest), CancellationToken.None);

        Assert.True(moved.IsSuccess);
        Assert.Equal(InvoicingMode.PayFlexTest, moved.Value.Mode);
        Assert.False(moved.Value.AutoIssueEnabled);
        Assert.Equal(InvoicingMode.Simulation, (await RowOfAsync(db, other.Id)).Mode);
    }

    [RequiresDockerFact]
    public async Task APayFlexMode_IsRefusedForAShopWithNoAccountForIt_AndLiveOnAServerThatDoesNotAllowIt()
    {
        await using var db = fixture.CreateContext(FakeCurrentUser.SuperAdmin());
        await using var transaction = await db.Database.BeginTransactionAsync();
        var shop = await ShopAsync(db, "Goldman");
        var handler = new ChangeTenantInvoicingModeCommandHandler(Service(db), Issuer(db, new FakePayFlex(), allowLive: false));

        var noAccount = await handler.Handle(new ChangeTenantInvoicingModeCommand(shop.Id, InvoicingMode.PayFlexTest), CancellationToken.None);
        var locked = await handler.Handle(new ChangeTenantInvoicingModeCommand(shop.Id, InvoicingMode.PayFlexLive), CancellationToken.None);

        Assert.Equal(InvoicingErrors.PayFlexAccountMissing, noAccount.Error);
        Assert.Equal(InvoicingErrors.LiveLocked, locked.Error);
        Assert.Equal(InvoicingMode.Simulation, (await RowOfAsync(db, shop.Id)).Mode);
    }

    [RequiresDockerFact]
    public async Task RemovingTheAccount_SendsTheShopBackToTheDemo_AndLeavesTheOtherAlone()
    {
        await using var db = fixture.CreateContext(FakeCurrentUser.SuperAdmin());
        await using var transaction = await db.Database.BeginTransactionAsync();
        var named = await ShopAsync(db, "Goldman");
        var other = await ShopAsync(db, "Silverman");
        var saver = Saver(db, new FakePayFlex());
        await saver.Handle(Save(named.Id), CancellationToken.None);
        await saver.Handle(Save(other.Id), CancellationToken.None);
        await Service(db).ChangeAsync(named.Id, s => s.ChangeMode(InvoicingMode.PayFlexTest), CancellationToken.None);

        var removed = await new RemoveTenantPayFlexAccountCommandHandler(Service(db))
            .Handle(new RemoveTenantPayFlexAccountCommand(named.Id), CancellationToken.None);

        Assert.True(removed.IsSuccess);
        Assert.Null(removed.Value.PayFlexAccount);
        Assert.Equal(InvoicingMode.Simulation, removed.Value.Mode);
        Assert.NotNull((await RowOfAsync(db, other.Id)).PayFlexAccount);
    }

    [RequiresDockerFact]
    public async Task TheScreenIsToldWhichWaysTheShopSells_AndWhichInvoicesCanGoOut()
    {
        await using var db = fixture.CreateContext(FakeCurrentUser.SuperAdmin());
        await using var transaction = await db.Database.BeginTransactionAsync();
        var shop = await ShopAsync(db, "Goldman");

        // On the counter's plan alone, in the demo: a fiş can be invoiced, an online order — with no site — has none to be.
        var told = await new GetTenantInvoicingQueryHandler(Service(db, modules: TenantModules.Core))
            .Handle(new GetTenantInvoicingQuery(shop.Id), CancellationToken.None);

        Assert.True(told.IsSuccess);
        Assert.True(told.Value.SellsAtCounter);
        Assert.False(told.Value.SellsOnline);
        Assert.True(told.Value.CanIssueCounter);
        Assert.Null(told.Value.PayFlexAccount);
    }

    [RequiresDockerFact]
    public async Task APasswordThatNoLongerOpens_IsToldToTheAdmin_WhoSavesItAgain()
    {
        await using var db = fixture.CreateContext(FakeCurrentUser.SuperAdmin());
        await using var transaction = await db.Database.BeginTransactionAsync();
        var shop = await ShopAsync(db, "Goldman");
        await Saver(db, new FakePayFlex()).Handle(Save(shop.Id), CancellationToken.None);

        // The row copied to another shop would carry a ciphertext sealed for this one — as a restored database does.
        var row = await db.InvoicingSettings.SingleAsync(s => s.TenantId == shop.Id);
        var copied = await ShopAsync(db, "Copy", withSettings: false);
        var clone = Settings();
        clone.TenantId = copied.Id;
        clone.SetPayFlexAccount(row.PayFlexAccount!, row.PayFlexProtectedPassword!, Now);
        db.InvoicingSettings.Add(clone);
        await db.SaveChangesAsync();

        var told = await Service(db).DescribeAsync(copied.Id, CancellationToken.None);

        Assert.True(told.Value.PayFlexAccount!.RequiresResave);
        Assert.False((await Service(db).DescribeAsync(shop.Id, CancellationToken.None)).Value.PayFlexAccount!.RequiresResave);
    }
}
