using System.Threading.Channels;
using KuyumSmart.Application.Common.Interfaces.Services;
using KuyumSmart.Application.Common.Options;
using KuyumSmart.Application.Common.Tenancy;
using KuyumSmart.Application.Compliance.Common;
using KuyumSmart.Application.Compliance.FreezeList;
using KuyumSmart.Application.Notifications.Common;
using KuyumSmart.Application.Tenants.SetCompliance;
using KuyumSmart.Domain.Compliance;
using KuyumSmart.Domain.Counterparties;
using KuyumSmart.Domain.CurrentAccounts;
using KuyumSmart.Domain.Tenants;
using KuyumSmart.Domain.Valuables;
using KuyumSmart.Infrastructure.Data;
using KuyumSmart.Infrastructure.Tenancy;
using KuyumSmart.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using static KuyumSmart.Tests.TestSupport.FakeFreezeListSource;

namespace KuyumSmart.Tests.Compliance;

[Collection(SqlServerCollection.Name)]
public class OpenRelationshipRescanTests(SqlServerFixture fixture) : IAsyncLifetime
{
    private const string ListedNationalId = "12345678901";

    private static readonly DateTimeOffset Start = new(2026, 10, 12, 9, 0, 0, TimeSpan.Zero);

    private readonly FakeFreezeListSource _source = new();
    private readonly ManualTimeProvider _clock = new(Start);
    private readonly FreezeListIndexCache _cache = new();

    private sealed class SilentBus : INotificationEventBus
    {
        public ChannelReader<NotificationSseEvent> Subscribe(int userId) => throw new NotSupportedException();

        public void Unsubscribe(int userId, ChannelReader<NotificationSseEvent> reader) =>
            throw new NotSupportedException();

        public void Publish(int userId, NotificationSseEvent evt) { }
    }

    /// <summary>A tenant's three cards: settled, owed by it (₺ +500, the listed person) and owing it (−2 gram has).</summary>
    private sealed record Seeded(int TenantId, int SettledId, int ListedOwingId, int OwedGoldId);

    public Task InitializeAsync()
    {
        _source.Answer =
        [
            Row(1, "AHMET ÖRNEK", ListedNationalId),
            .. Enumerable.Range(2, 9).Select(i => Row(i, $"KISI {i} SOYAD")),
        ];
        return FreezeListRefresherTests.ResetAsync(fixture);
    }

    public Task DisposeAsync() => Task.CompletedTask;

    private FreezeListRefresher Refresher(ApplicationDbContext db) =>
        new(db, _source, _clock, Options.Create(new FreezeListOptions()), NullLogger<FreezeListRefresher>.Instance);

    private FreezeListScreener Screener(ApplicationDbContext db) =>
        new(
            db,
            Refresher(db),
            _cache,
            new ComplianceNotifier(db, new TenantOwnerNotifier(db, new RoleQueries(db), new SilentBus())),
            _clock,
            Options.Create(new FreezeListOptions())
        );

    /// <summary>
    /// The rescan as the daily job runs it: in the platform scope, on a container whose every scope screens with
    /// <paramref name="screening"/> — the real screener on that scope's context unless a test says otherwise.
    /// </summary>
    private async Task<int> CatchUpAsync(Func<ApplicationDbContext, IComplianceScreening>? screening = null)
    {
        await using var services = FixtureServices.Create(
            fixture,
            s =>
                s.AddScoped<IComplianceScreening>(p =>
                {
                    var db = p.GetRequiredService<ApplicationDbContext>();
                    return screening?.Invoke(db) ?? Screener(db);
                })
        );
        await using var platform = services.CreateAsyncScope();
        platform.ServiceProvider.GetRequiredService<DataScopeHolder>().SetOnce(DataScope.Platform);
        return await ActivatorUtilities
            .CreateInstance<OpenRelationshipRescan>(platform.ServiceProvider)
            .CatchUpAsync(CancellationToken.None);
    }

    /// <summary>Screens as the real screener does, and remembers the data scope each card was screened in.</summary>
    private sealed class ScopeRecording(
        IComplianceScreening inner,
        ApplicationDbContext db,
        List<(int CounterpartyId, DataScope Scope)> calls
    ) : IComplianceScreening
    {
        public Task<bool> ScreenAsync(int counterpartyId, ScreeningTrigger trigger, CancellationToken cancellationToken)
        {
            calls.Add((counterpartyId, db.DataScope));
            return inner.ScreenAsync(counterpartyId, trigger, cancellationToken);
        }
    }

    /// <summary>Screens every card as the real screener does, except one, which throws.</summary>
    private sealed class FailingFor(int failingCardId, IComplianceScreening inner) : IComplianceScreening
    {
        public Task<bool> ScreenAsync(
            int counterpartyId,
            ScreeningTrigger trigger,
            CancellationToken cancellationToken
        ) =>
            counterpartyId == failingCardId
                ? throw new DbUpdateException("deadlock, twice")
                : inner.ScreenAsync(counterpartyId, trigger, cancellationToken);
    }

    private async Task RefreshAsync()
    {
        await using var db = fixture.CreateContext();
        await Refresher(db).EnsureFreshAsync(TimeSpan.Zero, CancellationToken.None);
    }

    private async Task<Seeded> TenantAsync()
    {
        var tenantId = await TenantSeed.TenantAsync(fixture);
        var settled = await CardAsync(tenantId, "Veli Toprak", "99999999999", (SettlementUnit.TRY, 500m, 500m));
        var listed = await CardAsync(tenantId, "Ahmet Örnek", ListedNationalId, (SettlementUnit.TRY, 500m, 0m));
        var owed = await CardAsync(tenantId, "Ali Kaya", "88888888880", (SettlementUnit.PureGoldGram, 0m, 2m));
        return new Seeded(tenantId, settled, listed, owed);
    }

    /// <summary>A card with its account and one balance: <paramref name="posted"/> is (unit, debited, collected).</summary>
    private async Task<int> CardAsync(
        int tenantId,
        string name,
        string nationalId,
        (SettlementUnit Unit, decimal Debited, decimal Collected) posted
    )
    {
        await using var db = fixture.CreateContext(FakeCurrentUser.OnTenant(tenantId));
        var card = new Counterparty
        {
            TenantId = tenantId,
            FullName = name,
            Type = CounterpartyType.Individual,
            NationalId = nationalId,
        };
        db.Counterparties.Add(card);
        await db.SaveChangesAsync();

        var account = CurrentAccount.Open(card.Id);
        account.TenantId = tenantId;
        db.CurrentAccounts.Add(account);
        await db.SaveChangesAsync();

        var balance = CurrentAccountBalance.Open(account.Id, posted.Unit);
        balance.TenantId = tenantId;
        foreach (
            var (type, amount) in new[]
            {
                (CurrentAccountEntryType.Sale, posted.Debited),
                (CurrentAccountEntryType.Collection, posted.Collected),
            }
        )
        {
            if (amount == 0m)
                continue;

            var entry = CurrentAccountEntry.Create(
                account.Id,
                posted.Unit,
                amount,
                type,
                new CurrentAccountEntryContext(Start, ActorId: null, "Ayşe")
            );
            entry.TenantId = tenantId;
            db.CurrentAccountEntries.Add(entry);
            balance.Post(entry);
        }

        db.CurrentAccountBalances.Add(balance);
        await db.SaveChangesAsync();
        return card.Id;
    }

    private async Task<List<FreezeListScreening>> ScreeningsAsync(int tenantId)
    {
        await using var db = fixture.CreateContext();
        return await db.FreezeListScreenings.IgnoreQueryFilters().Where(s => s.TenantId == tenantId).ToListAsync();
    }

    [RequiresDockerFact]
    public async Task AfterANewVersion_EveryCardWithAnOpenBalance_IsScreened_InEveryTenant()
    {
        var first = await TenantAsync();
        var second = await TenantAsync();
        await RefreshAsync();

        var scanned = await CatchUpAsync();

        // At least these four: any other tenant's open accounts in the test database are screened too.
        Assert.True(scanned >= 4, $"scanned {scanned}");
        foreach (var tenant in new[] { first, second })
        {
            var screenings = await ScreeningsAsync(tenant.TenantId);
            Assert.Equal(
                new[] { tenant.ListedOwingId, tenant.OwedGoldId }.Order(),
                screenings.Select(s => s.CounterpartyId).Order()
            );
            Assert.All(screenings, s => Assert.Equal(ScreeningTrigger.ListChanged, s.Trigger));

            await using var db = fixture.CreateContext();
            var match = await db.FreezeListMatches.IgnoreQueryFilters().SingleAsync(m => m.TenantId == tenant.TenantId);
            Assert.Equal((tenant.ListedOwingId, FreezeListMatchStatus.Pending), (match.CounterpartyId, match.Status));
        }

        await using var read = fixture.CreateContext();
        var status = await read.FreezeListStatuses.AsNoTracking().SingleAsync();
        Assert.Equal(await read.FreezeListVersions.MaxAsync(v => v.Id), status.LastRescannedVersionId);
    }

    /// <summary>
    /// The rescan lists the cards across every tenant, and screens each one in its own tenant's scope: the screener,
    /// its notice to the owners and the settings it asks read and write that tenant's rows alone.
    /// </summary>
    [RequiresDockerFact]
    public async Task EachCard_IsScreenedInItsOwnTenant()
    {
        var first = await TenantAsync();
        var second = await TenantAsync();
        await RefreshAsync();
        var calls = new List<(int CounterpartyId, DataScope Scope)>();
        var tenantOf = new[] { first, second }
            .SelectMany(tenant =>
                new[] { tenant.ListedOwingId, tenant.OwedGoldId }.Select(card => (card, tenant.TenantId))
            )
            .ToDictionary(pair => pair.card, pair => pair.TenantId);

        await CatchUpAsync(db => new ScopeRecording(Screener(db), db, calls));

        var ours = calls.Where(c => tenantOf.ContainsKey(c.CounterpartyId)).ToList();
        Assert.Equal(4, ours.Count);
        Assert.All(ours, call => Assert.Equal(DataScope.Tenant(tenantOf[call.CounterpartyId]), call.Scope));
    }

    [RequiresDockerFact]
    public async Task TheSameVersion_IsNotRescannedTwice()
    {
        await TenantAsync();
        await RefreshAsync();
        Assert.True(await CatchUpAsync() >= 2);

        Assert.Equal(0, await CatchUpAsync());
    }

    [RequiresDockerFact]
    public async Task ASettledCard_IsNotRescanned()
    {
        var tenant = await TenantAsync();
        await RefreshAsync();

        await CatchUpAsync();

        Assert.DoesNotContain(await ScreeningsAsync(tenant.TenantId), s => s.CounterpartyId == tenant.SettledId);
    }

    [RequiresDockerFact]
    public async Task OneCardFailing_StillScreensTheRest_AndTheVersionIsScreenedAgainNextTime()
    {
        var tenant = await TenantAsync();
        await RefreshAsync();

        await CatchUpAsync(db => new FailingFor(tenant.OwedGoldId, Screener(db)));

        Assert.Equal([tenant.ListedOwingId], (await ScreeningsAsync(tenant.TenantId)).Select(s => s.CounterpartyId));
        await using (var read = fixture.CreateContext())
            Assert.Null((await read.FreezeListStatuses.AsNoTracking().SingleAsync()).LastRescannedVersionId);

        Assert.True(await CatchUpAsync() >= 2);
        Assert.Contains(await ScreeningsAsync(tenant.TenantId), s => s.CounterpartyId == tenant.OwedGoldId);
        Assert.Equal(0, await CatchUpAsync());
    }

    [RequiresDockerFact]
    public async Task ATenantMasakWasOffFor_IsScreenedOnTheNextRun_OnceItIsTurnedBackOn()
    {
        var tenant = await TenantAsync();
        await using (var db = fixture.CreateContext())
        {
            db.TenantSettings.Add(new TenantSettings { TenantId = tenant.TenantId, ComplianceEnabled = false });
            await db.SaveChangesAsync();
        }
        await RefreshAsync();
        await CatchUpAsync();
        Assert.Empty(await ScreeningsAsync(tenant.TenantId));

        await using (var platform = fixture.CreateContext(FakeCurrentUser.SuperAdmin()))
            Assert.True(
                (
                    await new SetTenantComplianceCommandHandler(platform).Handle(
                        new SetTenantComplianceCommand(tenant.TenantId, true),
                        CancellationToken.None
                    )
                ).IsSuccess
            );
        Assert.True(await CatchUpAsync() >= 2);

        Assert.Equal(
            new[] { tenant.ListedOwingId, tenant.OwedGoldId }.Order(),
            (await ScreeningsAsync(tenant.TenantId)).Select(s => s.CounterpartyId).Order()
        );
    }

    [RequiresDockerFact]
    public async Task WithNoListYet_NothingIsScanned()
    {
        var tenant = await TenantAsync();

        var scanned = await CatchUpAsync();

        Assert.Equal(0, scanned);
        Assert.Empty(await ScreeningsAsync(tenant.TenantId));
        await using var db = fixture.CreateContext();
        Assert.Null((await db.FreezeListStatuses.AsNoTracking().SingleAsync()).LastRescannedVersionId);
    }
}
