using KuyumSmart.Application.Common.Options;
using KuyumSmart.Application.Compliance.FreezeList;
using KuyumSmart.Domain.Compliance;
using KuyumSmart.Infrastructure.Data;
using KuyumSmart.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace KuyumSmart.Tests.Compliance;

[Collection(SqlServerCollection.Name)]
public class FreezeListRefresherTests(SqlServerFixture fixture) : IAsyncLifetime
{
    private static readonly DateTimeOffset Start = new(2026, 10, 12, 9, 0, 0, TimeSpan.Zero);

    private readonly FakeFreezeListSource _source = new() { Answer = FakeFreezeListSource.List(10) };
    private readonly ManualTimeProvider _clock = new(Start);
    private readonly FreezeListIndexCache _cache = new();

    public Task InitializeAsync() => ResetAsync(fixture);

    public Task DisposeAsync() => Task.CompletedTask;

    internal static async Task ResetAsync(SqlServerFixture fixture)
    {
        await using var db = fixture.CreateContext();
        await db.FreezeListScreenings.IgnoreQueryFilters().ExecuteDeleteAsync();
        await db.FreezeListMatches.IgnoreQueryFilters().ExecuteDeleteAsync();
        await db.FreezeListEntries.ExecuteDeleteAsync();
        await db.FreezeListStatuses.ExecuteUpdateAsync(s =>
            s.SetProperty(x => x.LastAttemptAt, (DateTimeOffset?)null)
                .SetProperty(x => x.LastConfirmedAt, (DateTimeOffset?)null)
                .SetProperty(x => x.ConsecutiveFailures, 0)
                .SetProperty(x => x.LastError, (string?)null)
                .SetProperty(x => x.LastRescannedVersionId, (int?)null)
        );
        await db.FreezeListVersions.ExecuteDeleteAsync();
    }

    private FreezeListRefresher Refresher(ApplicationDbContext db) =>
        new(db, _source, _clock, Options.Create(new FreezeListOptions()), NullLogger<FreezeListRefresher>.Instance);

    [RequiresDockerFact]
    public async Task TheFirstAsk_StoresTheListAsAVersion()
    {
        await using var db = fixture.CreateContext();

        var freshness = await Refresher(db).EnsureFreshAsync(TimeSpan.FromMinutes(1), CancellationToken.None);

        Assert.True(freshness.Changed);
        Assert.False(freshness.Stale);
        Assert.Equal(10, await db.FreezeListEntries.CountAsync());
        var version = await db.FreezeListVersions.SingleAsync();
        Assert.Equal(freshness.VersionId, version.Id);
        Assert.Equal(10, version.DomesticCount);
        Assert.Equal(Start, (await db.FreezeListStatuses.SingleAsync()).LastConfirmedAt);
    }

    [RequiresDockerFact]
    public async Task WithinTheFreshnessWindow_MasakIsNotAskedAgain()
    {
        await using var db = fixture.CreateContext();
        await Refresher(db).EnsureFreshAsync(TimeSpan.FromMinutes(1), CancellationToken.None);
        _clock.Advance(TimeSpan.FromSeconds(30));

        var freshness = await Refresher(db).EnsureFreshAsync(TimeSpan.FromMinutes(1), CancellationToken.None);

        Assert.Equal(1, _source.Calls);
        Assert.False(freshness.Changed);
    }

    [RequiresDockerFact]
    public async Task TheSameListAgain_WritesNoNewVersion_ButConfirmsIt()
    {
        await using var db = fixture.CreateContext();
        await Refresher(db).EnsureFreshAsync(TimeSpan.Zero, CancellationToken.None);
        _clock.Advance(TimeSpan.FromMinutes(30));

        var freshness = await Refresher(db).EnsureFreshAsync(TimeSpan.Zero, CancellationToken.None);

        Assert.False(freshness.Changed);
        Assert.Equal(1, await db.FreezeListVersions.CountAsync());
        Assert.Equal(Start.AddMinutes(30), (await db.FreezeListStatuses.AsNoTracking().SingleAsync()).LastConfirmedAt);
    }

    [RequiresDockerFact]
    public async Task AChangedList_ReplacesEveryRow()
    {
        await using var db = fixture.CreateContext();
        await Refresher(db).EnsureFreshAsync(TimeSpan.Zero, CancellationToken.None);
        _source.Answer = [.. FakeFreezeListSource.List(9), FakeFreezeListSource.Row(99, "YENI KISI")];

        var freshness = await Refresher(db).EnsureFreshAsync(TimeSpan.Zero, CancellationToken.None);

        Assert.True(freshness.Changed);
        Assert.Equal(2, await db.FreezeListVersions.CountAsync());
        var numbers = await db.FreezeListEntries.Select(e => e.SourceNumber).OrderBy(n => n).ToListAsync();
        Assert.Equal([1, 2, 3, 4, 5, 6, 7, 8, 9, 99], numbers);
    }

    [RequiresDockerFact]
    public async Task AFailedFetch_IsTriedAgainOnlyAfterTheFreshnessWindow()
    {
        await using var db = fixture.CreateContext();
        await Refresher(db).EnsureFreshAsync(TimeSpan.Zero, CancellationToken.None);
        _source.Fail = new HttpRequestException("down");
        _clock.Advance(TimeSpan.FromMinutes(2));

        var first = await Refresher(db).EnsureFreshAsync(TimeSpan.FromMinutes(1), CancellationToken.None);
        _clock.Advance(TimeSpan.FromSeconds(20));
        var second = await Refresher(db).EnsureFreshAsync(TimeSpan.FromMinutes(1), CancellationToken.None);

        Assert.True(first.Stale);
        Assert.True(second.Stale);
        Assert.Equal(2, _source.Calls);
        var status = await db.FreezeListStatuses.AsNoTracking().SingleAsync();
        Assert.Equal(1, status.ConsecutiveFailures);
        Assert.Equal(Start, status.LastConfirmedAt);
        Assert.Equal(10, await db.FreezeListEntries.CountAsync());
    }

    [RequiresDockerFact]
    public async Task ASuspiciouslyShortList_IsRefused_AndTheOldOneKept()
    {
        await using var db = fixture.CreateContext();
        await Refresher(db).EnsureFreshAsync(TimeSpan.Zero, CancellationToken.None);
        _source.Answer = FakeFreezeListSource.List(7);

        var freshness = await Refresher(db).EnsureFreshAsync(TimeSpan.Zero, CancellationToken.None);

        Assert.True(freshness.Stale);
        Assert.False(freshness.Changed);
        Assert.Equal(1, await db.FreezeListVersions.CountAsync());
        Assert.Equal(10, await db.FreezeListEntries.CountAsync());
    }

    [RequiresDockerFact]
    public async Task AnUnknownSanctionType_IsRefused_AndTheOldOneKept()
    {
        await using var db = fixture.CreateContext();
        await Refresher(db).EnsureFreshAsync(TimeSpan.Zero, CancellationToken.None);
        _source.Answer = [.. FakeFreezeListSource.List(10), FakeFreezeListSource.Row(11, "A B", sanction: "Yeni tür")];

        var freshness = await Refresher(db).EnsureFreshAsync(TimeSpan.Zero, CancellationToken.None);

        Assert.True(freshness.Stale);
        Assert.Equal(10, await db.FreezeListEntries.CountAsync());
    }

    [RequiresDockerFact]
    public async Task TheIndexCache_FollowsTheCurrentVersion()
    {
        await using var db = fixture.CreateContext();
        await Refresher(db).EnsureFreshAsync(TimeSpan.Zero, CancellationToken.None);
        var first = await _cache.GetAsync(db, CancellationToken.None);
        _source.Answer = [.. FakeFreezeListSource.List(10), FakeFreezeListSource.Row(11, "YENI KISI")];
        await Refresher(db).EnsureFreshAsync(TimeSpan.Zero, CancellationToken.None);

        var second = await _cache.GetAsync(db, CancellationToken.None);

        Assert.Equal(10, first.Count);
        Assert.Equal(11, second.Count);
        Assert.NotEqual(first.VersionId, second.VersionId);
        Assert.Same(second, await _cache.GetAsync(db, CancellationToken.None));
    }
}
