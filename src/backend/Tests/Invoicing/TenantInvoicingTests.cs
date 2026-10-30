using KuyumSmart.Application.Common.Extensions;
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
using KuyumSmart.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;
using static KuyumSmart.Tests.Invoicing.InvoicingTestData;

namespace KuyumSmart.Tests.Invoicing;

/// <summary>
/// A platform admin setting up another tenant's PayFlex account and mode. The rule that matters most: the admin belongs to
/// no tenant, so a handler reads every tenant's rows with <c>AcrossTenants()</c> and must name the one it changes — or it would
/// change whichever tenant's row came first. Every case here is two tenants, and the one that was not named must come out as
/// it went in; the checks read the same way.
/// </summary>
/// <remarks>
/// <b>Against a real server</b>, because what is under test is which row a query finds and which tenant a new row is
/// stamped with — the filter, the unique index and the interceptor — none of which an in-memory provider has.
/// </remarks>
[Collection(SqlServerCollection.Name)]
public class TenantInvoicingTests(SqlServerFixture fixture)
{
    private static readonly ISecretProtector Protector = TestSecretProtector.Instance;

    private const TenantModules Both = TenantModules.Core | TenantModules.Marketplace;

    /// <summary>The settings as the app wires them, on a server that issues live invoices or does not.</summary>
    private static InvoicingSettingsService SettingsOf(ApplicationDbContext db, bool allowLive = false) =>
        new(
            db,
            Protector,
            Microsoft.Extensions.Options.Options.Create(new InvoicingOptions { AllowLive = allowLive }),
            new FixedTimeProvider(Now)
        );

    private static TenantInvoicingService Service(
        ApplicationDbContext db,
        bool allowLive = false,
        TenantModules modules = Both
    ) => new(db, SettingsOf(db, allowLive), new FixedSubscription(AccessLevel.Full, modules: modules));

    private static SaveTenantPayFlexAccountCommandHandler Saver(
        ApplicationDbContext db,
        FakePayFlex payFlex,
        bool allowLive = false,
        TenantModules modules = Both
    ) =>
        new(Service(db, allowLive, modules), SettingsOf(db, allowLive), payFlex, Protector, new FixedTimeProvider(Now));

    private static SaveTenantPayFlexAccountCommand Save(
        int tenantId,
        PayFlexEnvironment environment = PayFlexEnvironment.Test
    ) => new(tenantId, environment, 1000, "DevTest", "s3cret", "ARI", "KGA", "KGF", "defaultgb", "defaultea");

    /// <summary>A tenant with the settings its owner would have saved — the seller and the rule, in the demo.</summary>
    private static async Task<Tenant> TenantAsync(ApplicationDbContext db, string name, bool withSettings = true)
    {
        var tenant = new Tenant { Name = name };
        db.Tenants.Add(tenant);
        await db.SaveChangesAsync();

        if (withSettings)
        {
            var settings = Settings();
            settings.TenantId = tenant.Id;
            db.InvoicingSettings.Add(settings);
            await db.SaveChangesAsync();
        }

        return tenant;
    }

    private static Task<InvoicingSettings> RowOfAsync(ApplicationDbContext db, int tenantId) =>
        db.InvoicingSettings.AcrossTenants().AsNoTracking().SingleAsync(s => s.TenantId == tenantId);

    [RequiresDockerFact]
    public async Task SavingTheAccount_ChangesTheNamedTenantAndNoOtherOne()
    {
        await using var db = fixture.CreateContext(FakeCurrentUser.SuperAdmin());
        await using var transaction = await db.Database.BeginTransactionAsync();
        var named = await TenantAsync(db, "Goldman");
        var other = await TenantAsync(db, "Silverman");

        var saved = await Saver(db, new FakePayFlex()).Handle(Save(named.Id), CancellationToken.None);

        Assert.True(saved.IsSuccess);
        Assert.Equal(1000, saved.Value.PayFlexAccount!.InstitutionId);
        Assert.Equal("DevTest", (await RowOfAsync(db, named.Id)).PayFlexAccount!.Username);
        Assert.Null((await RowOfAsync(db, other.Id)).PayFlexAccount);
    }

    [RequiresDockerFact]
    public async Task ATenantThatNeverSavedAnySettings_GetsARowOfItsOwn_NotOneBelongingToNoTenant()
    {
        // The interceptor that stamps a new row with the session's tenant has none to stamp for a platform admin.
        await using var db = fixture.CreateContext(FakeCurrentUser.SuperAdmin());
        await using var transaction = await db.Database.BeginTransactionAsync();
        var tenant = await TenantAsync(db, "Goldman", withSettings: false);

        var saved = await Saver(db, new FakePayFlex()).Handle(Save(tenant.Id), CancellationToken.None);

        Assert.True(saved.IsSuccess);
        Assert.NotNull((await RowOfAsync(db, tenant.Id)).PayFlexAccount);
        Assert.False(await db.InvoicingSettings.AcrossTenants().AsNoTracking().AnyAsync(s => s.TenantId == 0));
    }

    [RequiresDockerFact]
    public async Task ThePassword_IsSealedForTheTenantItBelongsTo_AndOpensForNoOther()
    {
        await using var db = fixture.CreateContext(FakeCurrentUser.SuperAdmin());
        await using var transaction = await db.Database.BeginTransactionAsync();
        var tenant = await TenantAsync(db, "Goldman");
        var other = await TenantAsync(db, "Silverman");

        await Saver(db, new FakePayFlex()).Handle(Save(tenant.Id), CancellationToken.None);

        var sealedPassword = (await RowOfAsync(db, tenant.Id)).PayFlexProtectedPassword!;
        Assert.True(Protector.TryUnprotect(sealedPassword, InvoicingSettings.SecretPurpose(tenant.Id), out var opened));
        Assert.Equal("s3cret", opened);
        Assert.False(Protector.TryUnprotect(sealedPassword, InvoicingSettings.SecretPurpose(other.Id), out _));
    }

    [RequiresDockerFact]
    public async Task AnUnknownTenant_IsNotFound_AndPayFlexIsNeverAskedForItsAccount()
    {
        await using var db = fixture.CreateContext(FakeCurrentUser.SuperAdmin());
        await using var transaction = await db.Database.BeginTransactionAsync();
        var payFlex = new FakePayFlex();

        var saved = await Saver(db, payFlex).Handle(Save(int.MaxValue), CancellationToken.None);

        Assert.Equal(TenantErrors.NotFound, saved.Error);
        Assert.Empty(payFlex.Verified);
        Assert.False(
            await db.InvoicingSettings.AcrossTenants().AsNoTracking().AnyAsync(s => s.TenantId == int.MaxValue)
        );
    }

    [RequiresDockerFact]
    public async Task AnAccountPayFlexRefuses_IsNotSaved_AndTheOneThereStays()
    {
        await using var db = fixture.CreateContext(FakeCurrentUser.SuperAdmin());
        await using var transaction = await db.Database.BeginTransactionAsync();
        var tenant = await TenantAsync(db, "Goldman");
        var payFlex = new FakePayFlex();
        await Saver(db, payFlex).Handle(Save(tenant.Id), CancellationToken.None);

        payFlex.VerifyAnswer = Result.Failure(InvoicingErrors.PayFlexInvalidCredentials);
        var typo = await Saver(db, payFlex)
            .Handle(Save(tenant.Id) with { Username = "DevTset" }, CancellationToken.None);

        Assert.Equal(InvoicingErrors.PayFlexInvalidCredentials, typo.Error);
        Assert.Equal("DevTest", (await RowOfAsync(db, tenant.Id)).PayFlexAccount!.Username);
    }

    [RequiresDockerFact]
    public async Task ALiveAccount_IsRefusedOnAServerThatDoesNotIssueLiveInvoices_WithoutAskingPayFlex()
    {
        await using var db = fixture.CreateContext(FakeCurrentUser.SuperAdmin());
        await using var transaction = await db.Database.BeginTransactionAsync();
        var tenant = await TenantAsync(db, "Goldman");
        var payFlex = new FakePayFlex();

        var saved = await Saver(db, payFlex, allowLive: false)
            .Handle(Save(tenant.Id, PayFlexEnvironment.Live), CancellationToken.None);

        Assert.Equal(InvoicingErrors.LiveLocked, saved.Error);
        Assert.Empty(payFlex.Verified);
        Assert.Null((await RowOfAsync(db, tenant.Id)).PayFlexAccount);
    }

    [RequiresDockerFact]
    public async Task ALiveAccount_IsSaved_WhereTheServerIssuesLiveInvoices()
    {
        await using var db = fixture.CreateContext(FakeCurrentUser.SuperAdmin());
        await using var transaction = await db.Database.BeginTransactionAsync();
        var tenant = await TenantAsync(db, "Goldman");

        var saved = await Saver(db, new FakePayFlex(), allowLive: true)
            .Handle(Save(tenant.Id, PayFlexEnvironment.Live), CancellationToken.None);

        Assert.True(saved.IsSuccess);
        Assert.Equal(PayFlexEnvironment.Live, saved.Value.PayFlexAccount!.Environment);
    }

    [RequiresDockerFact]
    public async Task ChangingTheMode_MovesTheNamedTenantAndSwitchesItsAutomaticRunOff()
    {
        await using var db = fixture.CreateContext(FakeCurrentUser.SuperAdmin());
        await using var transaction = await db.Database.BeginTransactionAsync();
        var named = await TenantAsync(db, "Goldman");
        var other = await TenantAsync(db, "Silverman");
        await Saver(db, new FakePayFlex()).Handle(Save(named.Id), CancellationToken.None);
        await Service(db).ChangeAsync(named.Id, s => s.SetAutoIssue(true, Now), CancellationToken.None);

        var moved = await new ChangeTenantInvoicingModeCommandHandler(Service(db), SettingsOf(db)).Handle(
            new ChangeTenantInvoicingModeCommand(named.Id, InvoicingMode.PayFlexTest),
            CancellationToken.None
        );

        Assert.True(moved.IsSuccess);
        Assert.Equal(InvoicingMode.PayFlexTest, moved.Value.Mode);
        Assert.False(moved.Value.AutoIssueEnabled);
        Assert.Equal(InvoicingMode.Simulation, (await RowOfAsync(db, other.Id)).Mode);
    }

    [RequiresDockerFact]
    public async Task APayFlexMode_IsRefusedForATenantWithNoAccountForIt_AndLiveOnAServerThatDoesNotAllowIt()
    {
        await using var db = fixture.CreateContext(FakeCurrentUser.SuperAdmin());
        await using var transaction = await db.Database.BeginTransactionAsync();
        var tenant = await TenantAsync(db, "Goldman");
        var handler = new ChangeTenantInvoicingModeCommandHandler(Service(db), SettingsOf(db));

        var noAccount = await handler.Handle(
            new ChangeTenantInvoicingModeCommand(tenant.Id, InvoicingMode.PayFlexTest),
            CancellationToken.None
        );
        var locked = await handler.Handle(
            new ChangeTenantInvoicingModeCommand(tenant.Id, InvoicingMode.PayFlexLive),
            CancellationToken.None
        );

        Assert.Equal(InvoicingErrors.PayFlexAccountMissing, noAccount.Error);
        Assert.Equal(InvoicingErrors.LiveLocked, locked.Error);
        Assert.Equal(InvoicingMode.Simulation, (await RowOfAsync(db, tenant.Id)).Mode);
    }

    [RequiresDockerFact]
    public async Task RemovingTheAccount_SendsTheTenantBackToTheDemo_AndLeavesTheOtherAlone()
    {
        await using var db = fixture.CreateContext(FakeCurrentUser.SuperAdmin());
        await using var transaction = await db.Database.BeginTransactionAsync();
        var named = await TenantAsync(db, "Goldman");
        var other = await TenantAsync(db, "Silverman");
        var saver = Saver(db, new FakePayFlex());
        await saver.Handle(Save(named.Id), CancellationToken.None);
        await saver.Handle(Save(other.Id), CancellationToken.None);
        await Service(db).ChangeAsync(named.Id, s => s.ChangeMode(InvoicingMode.PayFlexTest), CancellationToken.None);

        var removed = await new RemoveTenantPayFlexAccountCommandHandler(Service(db)).Handle(
            new RemoveTenantPayFlexAccountCommand(named.Id),
            CancellationToken.None
        );

        Assert.True(removed.IsSuccess);
        Assert.Null(removed.Value.PayFlexAccount);
        Assert.Equal(InvoicingMode.Simulation, removed.Value.Mode);
        Assert.NotNull((await RowOfAsync(db, other.Id)).PayFlexAccount);
    }

    [RequiresDockerFact]
    public async Task TheScreenIsToldWhichWaysTheTenantSells_AndWhichInvoicesCanGoOut()
    {
        await using var db = fixture.CreateContext(FakeCurrentUser.SuperAdmin());
        await using var transaction = await db.Database.BeginTransactionAsync();
        var tenant = await TenantAsync(db, "Goldman");

        // On the counter's plan alone, in the demo: a fiş can be invoiced, an online order — with no site — has none to be.
        var told = await new GetTenantInvoicingQueryHandler(Service(db, modules: TenantModules.Core)).Handle(
            new GetTenantInvoicingQuery(tenant.Id),
            CancellationToken.None
        );

        Assert.True(told.IsSuccess);
        Assert.True(told.Value.SellsAtCounter);
        Assert.False(told.Value.SellsOnline);
        Assert.True(told.Value.CanIssueCounter);
        Assert.Null(told.Value.PayFlexAccount);
    }

    [RequiresDockerFact]
    public async Task TheScreenIsToldWhichModesTheTenantMayBeMovedTo()
    {
        await using var db = fixture.CreateContext(FakeCurrentUser.SuperAdmin());
        await using var transaction = await db.Database.BeginTransactionAsync();
        var tenant = await TenantAsync(db, "Goldman");

        // No account: the demo, and nothing that goes through PayFlex.
        var bare = await Service(db).DescribeAsync(tenant.Id, CancellationToken.None);
        Assert.Equal([InvoicingMode.Simulation], bare.Value.SelectableModes);

        // A test account opens PayFlex's test environment, and is not a live one.
        var withTest = await Saver(db, new FakePayFlex()).Handle(Save(tenant.Id), CancellationToken.None);
        Assert.Equal([InvoicingMode.Simulation, InvoicingMode.PayFlexTest], withTest.Value.SelectableModes);

        // A live account, where the server issues live invoices: live, and no longer test.
        var withLive = await Saver(db, new FakePayFlex(), allowLive: true)
            .Handle(Save(tenant.Id, PayFlexEnvironment.Live), CancellationToken.None);
        Assert.Equal([InvoicingMode.Simulation, InvoicingMode.PayFlexLive], withLive.Value.SelectableModes);

        // The same row on a server that issues none — a database restored from production: live is not on offer,
        // whatever account the tenant arrived with.
        var restored = await Service(db, allowLive: false).DescribeAsync(tenant.Id, CancellationToken.None);
        Assert.Equal([InvoicingMode.Simulation], restored.Value.SelectableModes);
    }

    [RequiresDockerFact]
    public async Task TheModesOnOffer_AreExactlyTheOnesTheChangeTakes()
    {
        await using var db = fixture.CreateContext(FakeCurrentUser.SuperAdmin());
        await using var transaction = await db.Database.BeginTransactionAsync();
        var tenant = await TenantAsync(db, "Goldman");

        // With no account, with a test one and with a live one; on a server that issues live invoices and on one
        // that does not. The list is the change's own two refusals asked ahead of it, so the two cannot disagree.
        foreach (
            var environment in new PayFlexEnvironment?[] { null, PayFlexEnvironment.Test, PayFlexEnvironment.Live }
        )
        {
            if (environment is { } saved)
                Assert.True(
                    (
                        await Saver(db, new FakePayFlex(), allowLive: true)
                            .Handle(Save(tenant.Id, saved), CancellationToken.None)
                    ).IsSuccess
                );

            foreach (var allowLive in new[] { false, true })
            {
                var offered = (await Service(db, allowLive).DescribeAsync(tenant.Id, CancellationToken.None))
                    .Value
                    .SelectableModes;

                foreach (var mode in Enum.GetValues<InvoicingMode>())
                {
                    var moved = await new ChangeTenantInvoicingModeCommandHandler(
                        Service(db, allowLive),
                        SettingsOf(db, allowLive)
                    ).Handle(new ChangeTenantInvoicingModeCommand(tenant.Id, mode), CancellationToken.None);

                    Assert.Equal(offered.Contains(mode), moved.IsSuccess);
                }
            }
        }
    }

    [RequiresDockerFact]
    public async Task APasswordThatNoLongerOpens_IsToldToTheAdmin_WhoSavesItAgain()
    {
        await using var db = fixture.CreateContext(FakeCurrentUser.SuperAdmin());
        await using var transaction = await db.Database.BeginTransactionAsync();
        var tenant = await TenantAsync(db, "Goldman");
        await Saver(db, new FakePayFlex()).Handle(Save(tenant.Id), CancellationToken.None);

        // The row copied to another tenant would carry a ciphertext sealed for this one — as a restored database does.
        var row = await db.InvoicingSettings.AcrossTenants().SingleAsync(s => s.TenantId == tenant.Id);
        var copied = await TenantAsync(db, "Copy", withSettings: false);
        var clone = Settings();
        clone.TenantId = copied.Id;
        clone.SetPayFlexAccount(row.PayFlexAccount!, row.PayFlexProtectedPassword!, Now);
        db.InvoicingSettings.Add(clone);
        await db.SaveChangesAsync();

        var told = await Service(db).DescribeAsync(copied.Id, CancellationToken.None);

        Assert.True(told.Value.PayFlexAccount!.RequiresResave);
        Assert.False(
            (await Service(db).DescribeAsync(tenant.Id, CancellationToken.None)).Value.PayFlexAccount!.RequiresResave
        );
    }
}
