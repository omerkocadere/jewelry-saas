using System.Threading.Channels;
using KuyumSmart.Application.Common.Interfaces.Services;
using KuyumSmart.Application.Common.Options;
using KuyumSmart.Application.Common.Tenancy;
using KuyumSmart.Application.Compliance.Common;
using KuyumSmart.Application.Compliance.FreezeList;
using KuyumSmart.Application.Notifications.Common;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.Compliance;
using KuyumSmart.Domain.Counterparties;
using KuyumSmart.Domain.Notifications;
using KuyumSmart.Domain.Tenants;
using KuyumSmart.Infrastructure.Data;
using KuyumSmart.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using static KuyumSmart.Tests.TestSupport.FakeFreezeListSource;

namespace KuyumSmart.Tests.Compliance;

[Collection(SqlServerCollection.Name)]
public class FreezeListScreenerTests(SqlServerFixture fixture) : IAsyncLifetime
{
    private const string ListedNationalId = "12345678901";
    private const string ListedTaxNumber = "0471903308";

    private static readonly DateTimeOffset Start = new(2026, 10, 12, 9, 0, 0, TimeSpan.Zero);

    private readonly FakeFreezeListSource _source = new();
    private readonly ManualTimeProvider _clock = new(Start);

    /// <summary>Long enough that the next screening asks MASAK again.</summary>
    private static readonly TimeSpan PastTheFreshWindow = new FreezeListOptions().FreshFor + TimeSpan.FromMinutes(1);
    private readonly FreezeListIndexCache _cache = new();
    private int _tenant;
    private int _owner;

    private sealed class SilentBus : INotificationEventBus
    {
        public ChannelReader<NotificationSseEvent> Subscribe(int userId) => throw new NotSupportedException();

        public void Unsubscribe(int userId, ChannelReader<NotificationSseEvent> reader) =>
            throw new NotSupportedException();

        public void Publish(int userId, NotificationSseEvent evt) { }
    }

    private static IReadOnlyList<FreezeListRecord> TheList() =>
        [
            Row(1, "AHMET ÖRNEK", $"{ListedNationalId}/{ListedTaxNumber}"),
            Row(2, "ORNEK KURUM"),
            .. Enumerable.Range(3, 8).Select(i => Row(i, $"KISI {i} SOYAD")),
        ];

    public async Task InitializeAsync()
    {
        await FreezeListRefresherTests.ResetAsync(fixture);
        _source.Answer = TheList();
        await using (var db = fixture.CreateContext())
            await Refresher(db).EnsureFreshAsync(TimeSpan.Zero, CancellationToken.None);

        _tenant = await TenantSeed.TenantAsync(fixture);
        _owner = await TenantSeed.UserAsync(fixture, _tenant, Roles.TenantAdmin);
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

    /// <summary>A screening as every caller makes it: in the scope of the tenant whose card it is.</summary>
    private async Task<bool> ScreenAsync(
        int counterpartyId,
        ScreeningTrigger trigger = ScreeningTrigger.SaleCompletion,
        int? tenantId = null
    )
    {
        var tenant = tenantId ?? _tenant;
        await using var db = fixture.CreateContext(DataScope.Tenant(tenant));
        return await Screener(db).ScreenAsync(counterpartyId, trigger, CancellationToken.None);
    }

    private async Task<int> CardAsync(string name, string? nationalId, int? tenantId = null)
    {
        await using var db = fixture.CreateContext();
        var card = new Counterparty
        {
            TenantId = tenantId ?? _tenant,
            FullName = name,
            Type = CounterpartyType.Individual,
            NationalId = nationalId,
        };
        db.Counterparties.Add(card);
        await db.SaveChangesAsync();
        return card.Id;
    }

    private async Task<List<FreezeListMatch>> MatchesAsync(int? tenantId = null)
    {
        await using var db = fixture.CreateContext();
        var tenant = tenantId ?? _tenant;
        return await db
            .FreezeListMatches.IgnoreQueryFilters()
            .Where(m => m.TenantId == tenant)
            .OrderBy(m => m.Id)
            .ToListAsync();
    }

    private async Task<List<FreezeListScreening>> ScreeningsAsync(int? tenantId = null)
    {
        await using var db = fixture.CreateContext();
        var tenant = tenantId ?? _tenant;
        return await db
            .FreezeListScreenings.IgnoreQueryFilters()
            .Where(s => s.TenantId == tenant)
            .OrderBy(s => s.Id)
            .ToListAsync();
    }

    /// <summary>The owner's notifications, each checked to carry the tenant: one stamped otherwise never reaches the bell.</summary>
    private async Task<List<Notification>> OwnersNotificationsAsync()
    {
        await using var db = fixture.CreateContext();
        var rows = await db
            .Notifications.IgnoreQueryFilters()
            .Where(n => n.RecipientUserId == _owner)
            .OrderBy(n => n.Id)
            .ToListAsync();
        Assert.All(rows, row => Assert.Equal(_tenant, row.TenantId));
        return rows;
    }

    private async Task DecideAsync(int matchId, FreezeListMatchDecision decision, string? reason = null)
    {
        await using var db = fixture.CreateContext();
        var match = await db.FreezeListMatches.IgnoreQueryFilters().SingleAsync(m => m.Id == matchId);
        var decided = match.Decide(decision, reason, 11, "Ayşe Sahip", _clock.GetUtcNow());
        Assert.True(decided.IsSuccess);
        await db.SaveChangesAsync();
    }

    private async Task RefreshAsync()
    {
        await using var db = fixture.CreateContext();
        await Refresher(db).EnsureFreshAsync(TimeSpan.Zero, CancellationToken.None);
    }

    [RequiresDockerFact]
    public async Task ATenantWithMasakOff_IsNeitherScreenedNorHeld_EvenForAnOpenReview()
    {
        var ahmet = await CardAsync("Ahmet Örnek", ListedNationalId);
        Assert.True(await ScreenAsync(ahmet));

        await using (var db = fixture.CreateContext())
        {
            db.TenantSettings.Add(new TenantSettings { TenantId = _tenant, ComplianceEnabled = false });
            await db.SaveChangesAsync();
        }

        Assert.False(await ScreenAsync(ahmet));
        Assert.Single(await ScreeningsAsync());
        Assert.Single(await MatchesAsync());
    }

    [RequiresDockerFact]
    public async Task AClearCard_IsNotHeld_AndTheScreeningIsRecorded()
    {
        var veli = await CardAsync("Veli Toprak", "99999999999");

        var held = await ScreenAsync(veli);

        Assert.False(held);
        var screening = Assert.Single(await ScreeningsAsync());
        Assert.Equal(_tenant, screening.TenantId);
        Assert.Equal(ScreeningTrigger.SaleCompletion, screening.Trigger);
        Assert.False(screening.Held);
        await using var db = fixture.CreateContext();
        Assert.Equal(await db.FreezeListVersions.MaxAsync(v => v.Id), screening.VersionId);
        Assert.Empty(await MatchesAsync());
    }

    [RequiresDockerFact]
    public async Task ANumberHit_OpensAPendingReview_HoldsTheSale_AndTellsTheOwner()
    {
        var ahmet = await CardAsync("Ahmet Örnek", ListedNationalId);

        var held = await ScreenAsync(ahmet);

        Assert.True(held);
        var match = Assert.Single(await MatchesAsync());
        Assert.Equal(FreezeListMatchStatus.Pending, match.Status);
        Assert.Equal(FreezeListMatchKind.Number, match.Kind);
        Assert.Equal(1, match.EntrySourceNumber);
        Assert.Equal("AHMET ÖRNEK", match.EntryFullName);
        var told = Assert.Single(await OwnersNotificationsAsync());
        Assert.Equal(NotificationType.ComplianceReviewRequested, told.Type);
        Assert.Equal(match.Id, told.ReferenceId);
        Assert.Equal(_tenant, told.TenantId);
    }

    [RequiresDockerFact]
    public async Task ScreeningAgain_DoesNotOpenASecondReview_NorTellTheOwnerAgain()
    {
        var ahmet = await CardAsync("Ahmet Örnek", ListedNationalId);

        await ScreenAsync(ahmet);
        var second = await ScreenAsync(ahmet);

        Assert.True(second);
        Assert.Single(await MatchesAsync());
        Assert.Single(await OwnersNotificationsAsync());
        var screenings = await ScreeningsAsync();
        Assert.Equal(2, screenings.Count);
        Assert.All(screenings, s => Assert.True(s.Held));
    }

    [RequiresDockerFact]
    public async Task TwoScreeningsAtOnce_OpenOneReview()
    {
        var ahmet = await CardAsync("Ahmet Örnek", ListedNationalId);

        var verdicts = await Task.WhenAll(ScreenAsync(ahmet), ScreenAsync(ahmet));

        Assert.All(verdicts, Assert.True);
        Assert.Single(await MatchesAsync());
        Assert.Single(await OwnersNotificationsAsync());
    }

    [RequiresDockerFact]
    public async Task AFalseMatch_IsRemembered_AndNoLongerHolds()
    {
        var ahmet = await CardAsync("Ahmet Örnek", ListedNationalId);
        await ScreenAsync(ahmet);
        await DecideAsync((await MatchesAsync()).Single().Id, FreezeListMatchDecision.FalsePositive, "başka kişi");

        var held = await ScreenAsync(ahmet);

        Assert.False(held);
        Assert.Single(await MatchesAsync());
    }

    [RequiresDockerFact]
    public async Task ARememberedFalseMatch_IsAskedAgain_WhenTheCardsNameChanges()
    {
        var ahmet = await CardAsync("Ahmet Örnek", ListedNationalId);
        await ScreenAsync(ahmet);
        await DecideAsync((await MatchesAsync()).Single().Id, FreezeListMatchDecision.FalsePositive, "başka kişi");

        await using (var db = fixture.CreateContext())
            await db
                .Counterparties.IgnoreQueryFilters()
                .Where(c => c.Id == ahmet)
                .ExecuteUpdateAsync(s => s.SetProperty(c => c.FullName, "Ahmet Örnekoğlu"));
        var held = await ScreenAsync(ahmet);

        Assert.True(held);
        var matches = await MatchesAsync();
        Assert.Equal(2, matches.Count);
        Assert.NotEqual(matches[0].CardFingerprint, matches[1].CardFingerprint);
        Assert.Equal(FreezeListMatchStatus.Pending, matches[1].Status);
    }

    [RequiresDockerFact]
    public async Task ARememberedFalseMatch_IsAskedAgain_WhenTheCardsNumberChanges()
    {
        var ahmet = await CardAsync("Ahmet Örnek", ListedNationalId);
        await ScreenAsync(ahmet);
        await DecideAsync((await MatchesAsync()).Single().Id, FreezeListMatchDecision.FalsePositive, "başka kişi");

        // The card gains a second number, which the entry lists too: still a hit, but not the card the owner looked at.
        await using (var db = fixture.CreateContext())
            await db
                .Counterparties.IgnoreQueryFilters()
                .Where(c => c.Id == ahmet)
                .ExecuteUpdateAsync(s => s.SetProperty(c => c.TaxNumber, ListedTaxNumber));
        var held = await ScreenAsync(ahmet);

        Assert.True(held);
        var matches = await MatchesAsync();
        Assert.Equal(2, matches.Count);
        Assert.NotEqual(matches[0].CardFingerprint, matches[1].CardFingerprint);
        Assert.Equal(FreezeListMatchStatus.Pending, matches[1].Status);
    }

    [RequiresDockerFact]
    public async Task ARememberedFalseMatch_IsAskedAgain_WhenTheListEntryChanges()
    {
        var ahmet = await CardAsync("Ahmet Örnek", ListedNationalId);
        await ScreenAsync(ahmet);
        await DecideAsync((await MatchesAsync()).Single().Id, FreezeListMatchDecision.FalsePositive, "başka kişi");

        _source.Answer = [TheList()[0] with { BirthDate = "1966" }, .. TheList().Skip(1)];
        await RefreshAsync();
        var held = await ScreenAsync(ahmet);

        Assert.True(held);
        var matches = await MatchesAsync();
        Assert.Equal(2, matches.Count);
        Assert.NotEqual(matches[0].EntryFingerprint, matches[1].EntryFingerprint);
        Assert.Equal(FreezeListMatchStatus.Pending, matches[1].Status);
    }

    [RequiresDockerFact]
    public async Task ARememberedFalseMatch_SurvivesTheListBeingRenumbered()
    {
        var ahmet = await CardAsync("Ahmet Örnek", ListedNationalId);
        await ScreenAsync(ahmet);
        await DecideAsync((await MatchesAsync()).Single().Id, FreezeListMatchDecision.FalsePositive, "başka kişi");

        // A name is added at the top of MASAK's alphabetical list: every row after it moves down one number.
        _source.Answer =
        [
            Row(1, "AAA YENI KISI"),
            .. TheList().Select(record => record with { SourceNumber = record.SourceNumber + 1 }),
        ];
        await RefreshAsync();
        var held = await ScreenAsync(ahmet);

        Assert.False(held);
        Assert.Single(await MatchesAsync());
    }

    private async Task ChangeCardAsync(int cardId, string? name = null, string? nationalId = null)
    {
        await using var db = fixture.CreateContext();
        await db
            .Counterparties.IgnoreQueryFilters()
            .Where(c => c.Id == cardId)
            .ExecuteUpdateAsync(s =>
                s.SetProperty(c => c.FullName, c => name ?? c.FullName)
                    .SetProperty(c => c.NationalId, c => nationalId ?? c.NationalId)
            );
    }

    [RequiresDockerFact]
    public async Task AConfirmedCard_StaysHeld_WhenItsNumberIsChanged_AndTheOwnerIsAskedAgain()
    {
        var ahmet = await CardAsync("Ahmet Örnek", ListedNationalId);
        await ScreenAsync(ahmet);
        await DecideAsync((await MatchesAsync()).Single().Id, FreezeListMatchDecision.Confirmed);

        await ChangeCardAsync(ahmet, nationalId: "99999999990");
        var held = await ScreenAsync(ahmet);

        Assert.True(held);
        var matches = await MatchesAsync();
        Assert.Equal([FreezeListMatchStatus.Confirmed, FreezeListMatchStatus.Pending], matches.Select(m => m.Status));
        Assert.Equal(2, (await OwnersNotificationsAsync()).Count);
    }

    [RequiresDockerFact]
    public async Task AConfirmedCard_IsReleased_WhenItsEntryHasLeftTheList_EvenIfTheCardChanged()
    {
        var ahmet = await CardAsync("Ahmet Örnek", ListedNationalId);
        await ScreenAsync(ahmet);
        await DecideAsync((await MatchesAsync()).Single().Id, FreezeListMatchDecision.Confirmed);
        await ChangeCardAsync(ahmet, nationalId: "99999999990");

        _source.Answer = [.. TheList().Skip(1)];
        await RefreshAsync();
        var held = await ScreenAsync(ahmet);

        Assert.False(held);
    }

    [RequiresDockerFact]
    public async Task AnOldPendingReview_IsSuperseded_WhenTheCardChanges_AndTheNewOneHolds()
    {
        var ahmet = await CardAsync("Ahmet Örnek", ListedNationalId);
        await ScreenAsync(ahmet);

        await ChangeCardAsync(ahmet, name: "Ahmet Örnekoğlu");
        var held = await ScreenAsync(ahmet);

        Assert.True(held);
        var matches = await MatchesAsync();
        Assert.Equal([FreezeListMatchStatus.Superseded, FreezeListMatchStatus.Pending], matches.Select(m => m.Status));
    }

    [RequiresDockerFact]
    public async Task AWaitingCard_StaysHeld_WhenItIsEditedOffTheList_AndTheOwnerIsAskedAgain()
    {
        var ahmet = await CardAsync("Ahmet Örnek", ListedNationalId);
        await ScreenAsync(ahmet);

        await ChangeCardAsync(ahmet, nationalId: "99999999990");
        var held = await ScreenAsync(ahmet);

        Assert.True(held);
        var matches = await MatchesAsync();
        Assert.Equal([FreezeListMatchStatus.Superseded, FreezeListMatchStatus.Pending], matches.Select(m => m.Status));
        Assert.Equal(matches[0].EntryFingerprint, matches[1].EntryFingerprint);
        Assert.NotEqual(matches[0].CardFingerprint, matches[1].CardFingerprint);
        Assert.Equal(2, (await OwnersNotificationsAsync()).Count);
    }

    [RequiresDockerFact]
    public async Task AWaitingCard_IsReleased_WhenTheOwnerCallsItsNewReadingSomebodyElse()
    {
        var ahmet = await CardAsync("Ahmet Örnek", ListedNationalId);
        await ScreenAsync(ahmet);
        await ChangeCardAsync(ahmet, nationalId: "99999999990");
        await ScreenAsync(ahmet);

        await DecideAsync((await MatchesAsync())[1].Id, FreezeListMatchDecision.FalsePositive, "TC yanlış yazılmıştı");
        var held = await ScreenAsync(ahmet);

        Assert.False(held);
        Assert.Equal(2, (await MatchesAsync()).Count);
    }

    [RequiresDockerFact]
    public async Task AWaitingCard_IsReleased_WhenItsEntryLeavesTheList()
    {
        var ahmet = await CardAsync("Ahmet Örnek", ListedNationalId);
        await ScreenAsync(ahmet);
        await ChangeCardAsync(ahmet, nationalId: "99999999990");

        _source.Answer = [.. TheList().Skip(1)];
        await RefreshAsync();
        var held = await ScreenAsync(ahmet);

        Assert.False(held);
        Assert.Equal(FreezeListMatchStatus.Superseded, Assert.Single(await MatchesAsync()).Status);
    }

    [RequiresDockerFact]
    public async Task ASupersededReview_ComesBack_WhenTheCardIsChangedBack()
    {
        var ahmet = await CardAsync("Ahmet Örnek", ListedNationalId);
        await ScreenAsync(ahmet);
        await ChangeCardAsync(ahmet, name: "Ahmet Örnekoğlu");
        await ScreenAsync(ahmet);

        await ChangeCardAsync(ahmet, name: "Ahmet Örnek");
        var held = await ScreenAsync(ahmet);

        Assert.True(held);
        var matches = await MatchesAsync();
        Assert.Equal([FreezeListMatchStatus.Pending, FreezeListMatchStatus.Superseded], matches.Select(m => m.Status));
    }

    [RequiresDockerFact]
    public async Task AConfirmedMatch_KeepsHolding_UntilTheEntryLeavesTheList()
    {
        var ahmet = await CardAsync("Ahmet Örnek", ListedNationalId);
        await ScreenAsync(ahmet);
        await DecideAsync((await MatchesAsync()).Single().Id, FreezeListMatchDecision.Confirmed);
        Assert.True(await ScreenAsync(ahmet));

        // Nine rows of ten stay: above the share below which a list is refused as broken.
        _source.Answer = [.. TheList().Skip(1)];
        await RefreshAsync();
        var held = await ScreenAsync(ahmet);

        Assert.False(held);
    }

    [RequiresDockerFact]
    public async Task AnotherTenantsCardWithTheSameNumber_IsItsOwnReview()
    {
        var otherTenant = await TenantSeed.TenantAsync(fixture);
        var mine = await CardAsync("Ahmet Örnek", ListedNationalId);
        var theirs = await CardAsync("Ahmet Örnek", ListedNationalId, otherTenant);
        await ScreenAsync(mine);
        await DecideAsync((await MatchesAsync()).Single().Id, FreezeListMatchDecision.FalsePositive, "başka kişi");

        var held = await ScreenAsync(theirs, tenantId: otherTenant);

        Assert.True(held);
        var theirMatch = Assert.Single(await MatchesAsync(otherTenant));
        Assert.Equal(FreezeListMatchStatus.Pending, theirMatch.Status);
        Assert.Equal(FreezeListMatchStatus.FalsePositive, Assert.Single(await MatchesAsync()).Status);
    }

    [RequiresDockerFact]
    public async Task AStaleList_TellsTheOwnerOnce_AndStillLetsTheSaleThrough()
    {
        var veli = await CardAsync("Veli Toprak", "99999999999");
        _source.Fail = new HttpRequestException("down");

        _clock.Advance(PastTheFreshWindow);
        var first = await ScreenAsync(veli);
        _clock.Advance(PastTheFreshWindow);
        var second = await ScreenAsync(veli);

        Assert.False(first);
        Assert.False(second);
        var screenings = await ScreeningsAsync();
        Assert.Equal(2, screenings.Count);
        Assert.All(screenings, s => Assert.True(s.ListWasStale));
        var told = Assert.Single(await OwnersNotificationsAsync());
        Assert.Equal(NotificationType.ComplianceListUnavailable, told.Type);
        Assert.Equal(_tenant, told.TenantId);
    }

    [RequiresDockerFact]
    public async Task AListChangedScreening_DoesNotAskMasak()
    {
        var ahmet = await CardAsync("Ahmet Örnek", ListedNationalId);
        var asked = _source.Calls;
        _clock.Advance(PastTheFreshWindow);

        var held = await ScreenAsync(ahmet, ScreeningTrigger.ListChanged);

        Assert.True(held);
        Assert.Equal(asked, _source.Calls);
    }

    [RequiresDockerFact]
    public async Task AnUnknownCard_IsClear_AndRecordsNothing()
    {
        var held = await ScreenAsync(999_999);

        Assert.False(held);
        Assert.Empty(await ScreeningsAsync());
        Assert.Empty(await MatchesAsync());
    }

    /// <summary>A card is screened in its tenant's scope; asked outside one, there is no tenant to screen it
    /// for.</summary>
    [RequiresDockerFact]
    public async Task AScreeningOutsideATenantsScope_IsRefused()
    {
        var ahmet = await CardAsync("Ahmet Örnek", ListedNationalId);
        await using var platform = fixture.CreateContext(DataScope.Platform);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Screener(platform).ScreenAsync(ahmet, ScreeningTrigger.SaleCompletion, CancellationToken.None)
        );
        Assert.Empty(await ScreeningsAsync());
    }

    [RequiresDockerFact]
    public async Task AHeldCard_StaysHeld_AfterItIsDeleted()
    {
        // An invoice for a deleted customer's old fiş is screened; deleting the card is not the owner's decision.
        var ahmet = await CardAsync("Ahmet Örnek", ListedNationalId);
        Assert.True(await ScreenAsync(ahmet));
        await using (var db = fixture.CreateContext())
            await db
                .Counterparties.IgnoreQueryFilters()
                .Where(c => c.Id == ahmet)
                .ExecuteUpdateAsync(s => s.SetProperty(c => c.IsDeleted, true));

        var held = await ScreenAsync(ahmet, ScreeningTrigger.InvoiceIssue);

        Assert.True(held);
        Assert.Single(await MatchesAsync());
    }
}
