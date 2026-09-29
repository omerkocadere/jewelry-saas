using KuyumSmart.Application.Common.Interfaces;
using KuyumSmart.Domain.ExchangeRates;
using KuyumSmart.Infrastructure.Services.ExchangeRates;
using KuyumSmart.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace KuyumSmart.Tests.ExchangeRates;

/// <summary>The watcher turns a new row in the table into a new feed version within a second.</summary>
[Collection(SqlServerCollection.Name)]
public class RateFeedWatcherTests(SqlServerFixture fixture)
{
    private static readonly DateTimeOffset Start = new(2026, 9, 29, 9, 0, 0, TimeSpan.Zero);

    [RequiresDockerFact]
    public async Task ARowWrittenByTheJob_MovesTheFeedWithinASecond()
    {
        var db = fixture.CreateContext();
        await db.ExchangeRates.ExecuteDeleteAsync();
        await AddRowAsync(db);

        var (watcher, feed, time) = Build(() => fixture.CreateContext());
        await watcher.StartAsync(CancellationToken.None);
        await WaitUntilAsync(() => feed.Version > 0);
        var first = feed.Version;

        var changed = feed.ChangedAsync(CancellationToken.None);
        var newest = await AddRowAsync(db);
        time.Advance(RateFeedWatcher.Every);

        await changed.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(newest, feed.Version);
        Assert.True(feed.Version > first);
        await watcher.StopAsync(CancellationToken.None);
    }

    [RequiresDockerFact]
    public async Task AfterTheDatabaseComesBack_ItCarriesOn()
    {
        var db = fixture.CreateContext();
        await db.ExchangeRates.ExecuteDeleteAsync();
        var newest = await AddRowAsync(db);

        var down = true;
        var (watcher, feed, time) = Build(() =>
            down ? throw new InvalidOperationException("the database is unreachable") : fixture.CreateContext()
        );
        await watcher.StartAsync(CancellationToken.None);

        for (var i = 0; i < 5; i++)
            time.Advance(RateFeedWatcher.Every);
        await Task.Delay(50);
        Assert.Equal(0, feed.Version);

        down = false;
        time.Advance(RateFeedWatcher.Every);
        await WaitUntilAsync(() => feed.Version == newest);
        await watcher.StopAsync(CancellationToken.None);
    }

    [Fact]
    public async Task OnShutdown_ItStops()
    {
        var (watcher, _, _) = Build(() => throw new InvalidOperationException("no database in this test"));
        await watcher.StartAsync(CancellationToken.None);

        var stopped = watcher.StopAsync(CancellationToken.None);

        await stopped.WaitAsync(TimeSpan.FromSeconds(2));
        Assert.True(stopped.IsCompletedSuccessfully);
    }

    /// <summary>
    /// A read can throw an <see cref="OperationCanceledException"/> that has nothing to do with shutdown —
    /// a command timeout, a scope torn down early. Only the watcher's own <c>stoppingToken</c> being
    /// cancelled means "shutting down"; any other OCE is a failed read like any other, tried again next
    /// second, and must never fault the loop — this is the one BackgroundService that must never take the
    /// host down with it.
    /// </summary>
    [RequiresDockerFact]
    public async Task AnUnrelatedCancellation_KeepsTheWatcherRunning()
    {
        var db = fixture.CreateContext();
        await db.ExchangeRates.ExecuteDeleteAsync();
        var newest = await AddRowAsync(db);

        var threw = false;
        var (watcher, feed, time) = Build(() =>
        {
            if (threw)
                return fixture.CreateContext();

            threw = true;
            throw new OperationCanceledException();
        });

        await watcher.StartAsync(CancellationToken.None);
        // The do-while loop reads once immediately on start — that first read is the one that throws.
        await Task.Delay(50);

        Assert.False(watcher.ExecuteTask!.IsCompleted);

        time.Advance(RateFeedWatcher.Every);
        await WaitUntilAsync(() => feed.Version == newest);
        await watcher.StopAsync(CancellationToken.None);
    }

    private static (RateFeedWatcher Watcher, RateFeed Feed, FakeTimeProvider Time) Build(
        Func<IApplicationDbContext> context
    )
    {
        var feed = new RateFeed();
        var time = new FakeTimeProvider(Start);
        var scopes = new ServiceCollection()
            .AddScoped(_ => context())
            .BuildServiceProvider()
            .GetRequiredService<IServiceScopeFactory>();

        return (new RateFeedWatcher(scopes, feed, time, NullLogger<RateFeedWatcher>.Instance), feed, time);
    }

    private static async Task<long> AddRowAsync(IApplicationDbContext db)
    {
        var row = new ExchangeRate
        {
            Provider = Provider.Harem,
            CurrencyCode = CurrencyCode.HAS_ALTIN,
            BuyingPrice = 6_700m,
            SellingPrice = 6_730m,
            QueryDate = Start,
            RateDate = Start,
        };
        db.ExchangeRates.Add(row);
        await db.SaveChangesAsync(CancellationToken.None);
        return row.Id;
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        for (var i = 0; i < 200 && !condition(); i++)
            await Task.Delay(10);

        Assert.True(condition());
    }
}
