using KuyumSmart.Application.Common.Extensions;
using KuyumSmart.Application.Common.Options;
using KuyumSmart.Application.Invoicing.Common;
using KuyumSmart.Domain.Invoicing;
using KuyumSmart.Infrastructure.Data;
using KuyumSmart.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;
using static KuyumSmart.Tests.Invoicing.InvoicingTestData;

namespace KuyumSmart.Tests.Invoicing;

/// <summary>
/// The owner's side of the one place a tenant's invoicing settings are read and changed.
/// </summary>
/// <remarks>
/// <para>The service names the tenant on every read and write and sets the tenant filter aside — it has to, for the
/// platform admin (<see cref="TenantInvoicingTests"/>) and for the automatic run, which has no session at all. What is
/// pinned here is that the same road is right for the session that <i>has</i> a tenant: an owner's first save makes
/// their own tenant's row and no other, the next one finds that row rather than making a second, and the tenant next
/// door comes out as it went in.</para>
/// <para><b>Against a real server</b>, for the reason the platform's tests are: which row a query finds and which
/// tenant a new row is stamped with are the filter's, the unique index's and the context's stamp's to say.</para>
/// </remarks>
[Collection(SqlServerCollection.Name)]
public class InvoicingSettingsServiceTests(SqlServerFixture fixture)
{
    private static InvoicingSettingsService Service(ApplicationDbContext db, DateTimeOffset? at = null) =>
        new(
            db,
            TestSecretProtector.Instance,
            Microsoft.Extensions.Options.Options.Create(new InvoicingOptions()),
            new FixedTimeProvider(at ?? Now)
        );

    [RequiresDockerFact]
    public async Task AnOwnersFirstSave_MakesTheirTenantsRow_TheNextChangesIt_AndNoOtherTenantsIsTouched()
    {
        var owner = FakeCurrentUser.ATenant();
        var neighbour = FakeCurrentUser.ATenant();
        var mine = owner.TenantId!.Value;
        var theirs = neighbour.TenantId!.Value;

        await using (var db = fixture.CreateContext(neighbour))
        {
            db.InvoicingSettings.Add(Settings(laborSharePercent: 30m));
            await db.SaveChangesAsync();
        }

        await using (var db = fixture.CreateContext(owner))
        {
            var service = Service(db);
            Assert.Null(await service.FindAsync(mine, CancellationToken.None));

            // Never saved: the screen reads the defaults, the demo with nothing set.
            Assert.Null((await service.FindOrDefaultAsync(mine, CancellationToken.None)).LaborSharePercent);

            var first = await service.ChangeAsync(
                mine,
                s => s.UpdateRule(20m, "Takı", Seller, Carrier),
                CancellationToken.None
            );
            Assert.True(first.IsSuccess);
        }

        // Another request, as the owner's next save is: the row is found, not made again.
        await using (var db = fixture.CreateContext(owner))
        {
            var service = Service(db);

            var second = await service.ChangeAsync(
                mine,
                s => s.UpdateRule(25m, "Takı", Seller, Carrier),
                CancellationToken.None
            );
            Assert.True(second.IsSuccess);
            Assert.Equal(25m, (await service.FindAsync(mine, CancellationToken.None))!.LaborSharePercent);
        }

        await using var check = fixture.CreateContext(FakeCurrentUser.SuperAdmin());
        var rows = await check
            .InvoicingSettings.AcrossTenants()
            .AsNoTracking()
            .Where(s => s.TenantId == mine || s.TenantId == theirs)
            .ToListAsync();

        Assert.Equal(2, rows.Count);
        Assert.Equal(25m, rows.Single(s => s.TenantId == mine).LaborSharePercent);
        Assert.Equal(30m, rows.Single(s => s.TenantId == theirs).LaborSharePercent);
    }

    /// <summary>
    /// The mode a list or a badge reads, through <c>InvoicingSettingsExtensions.InvoicingSettingsOf</c>, which every
    /// read of one tenant's settings starts from: a tenant reads its own and never finds another's, and the platform
    /// admin reads the tenant it names — never whichever row comes first.
    /// </summary>
    [RequiresDockerFact]
    public async Task ATenantsMode_IsReadInItsOwnScope_OrNamedByThePlatform()
    {
        var owner = FakeCurrentUser.ATenant();
        var neighbour = FakeCurrentUser.ATenant();
        var mine = owner.TenantId!.Value;
        var theirs = neighbour.TenantId!.Value;

        await using (var db = fixture.CreateContext(owner))
        {
            var settings = Settings();
            settings.SetPayFlexAccount(
                Account(),
                TestSecretProtector.Instance.Protect("secret", InvoicingSettings.SecretPurpose(mine)),
                Now
            );
            Assert.True(settings.ChangeMode(InvoicingMode.PayFlexTest).IsSuccess);
            db.InvoicingSettings.Add(settings);
            await db.SaveChangesAsync();
        }

        await using (var db = fixture.CreateContext(neighbour))
        {
            db.InvoicingSettings.Add(Settings());
            await db.SaveChangesAsync();
        }

        await using (var db = fixture.CreateContext(owner))
            Assert.Equal(InvoicingMode.PayFlexTest, await db.GetInvoicingModeAsync(mine, CancellationToken.None));

        // The tenant next door never finds this tenant's row: it reads the demo, as for a tenant that saved nothing.
        await using (var db = fixture.CreateContext(neighbour))
            Assert.Equal(InvoicingMode.Simulation, await db.GetInvoicingModeAsync(mine, CancellationToken.None));

        await using (var db = fixture.CreateContext(FakeCurrentUser.SuperAdmin()))
        {
            Assert.Equal(InvoicingMode.PayFlexTest, await db.GetInvoicingModeAsync(mine, CancellationToken.None));
            Assert.Equal(InvoicingMode.Simulation, await db.GetInvoicingModeAsync(theirs, CancellationToken.None));
        }

        // A tenant that never saved any settings invoices in the demo.
        var newcomer = FakeCurrentUser.ATenant();
        await using var none = fixture.CreateContext(newcomer);
        Assert.Equal(
            InvoicingMode.Simulation,
            await none.GetInvoicingModeAsync(newcomer.TenantId!.Value, CancellationToken.None)
        );
    }

    [RequiresDockerFact]
    public async Task AChangeThatRefuses_SavesNothing()
    {
        var owner = FakeCurrentUser.ATenant();
        var mine = owner.TenantId!.Value;

        await using var db = fixture.CreateContext(owner);
        var service = Service(db);

        // A PayFlex mode with no account for it is the settings' own refusal: it comes back, and no row is left behind.
        var refused = await service.ChangeAsync(
            mine,
            s => s.ChangeMode(InvoicingMode.PayFlexTest),
            CancellationToken.None
        );

        Assert.True(refused.IsFailure);
        Assert.Equal(InvoicingErrors.PayFlexAccountMissing, refused.Error);

        await using var check = fixture.CreateContext(FakeCurrentUser.SuperAdmin());
        Assert.False(await check.InvoicingSettings.AcrossTenants().AsNoTracking().AnyAsync(s => s.TenantId == mine));
    }

    [RequiresDockerFact]
    public async Task TheOwnersScreen_IsToldTheRunIsNotRunning_ByTheServersClock()
    {
        var owner = FakeCurrentUser.ATenant();
        var mine = owner.TenantId!.Value;

        await using var db = fixture.CreateContext(owner);
        var switchedOn = await Service(db)
            .ChangeAsync(
                mine,
                s =>
                {
                    s.UpdateRule(20m, "Takı", Seller, Carrier);
                    return s.SetAutoIssue(true, Now);
                },
                CancellationToken.None
            );
        Assert.True(switchedOn.IsSuccess);

        // The same saved row, read ten minutes and twenty minutes after the run last got through a turn: the
        // verdict is the reading server's, and the screen is handed it rather than a timestamp to judge.
        var soon = await Service(db, at: Now.AddMinutes(10)).DescribeAsync(mine, CancellationToken.None);
        var late = await Service(db, at: Now.AddMinutes(20)).DescribeAsync(mine, CancellationToken.None);

        Assert.False(soon.AutoIssueStalled);
        Assert.True(late.AutoIssueStalled);
        Assert.Equal(Now, late.AutoIssueCheckedUntil);
    }
}
