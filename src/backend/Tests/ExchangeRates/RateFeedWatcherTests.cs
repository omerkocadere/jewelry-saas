using KuyumSmart.Api.Extensions;
using KuyumSmart.Application.Common.Interfaces;
using KuyumSmart.Application.Common.Interfaces.Tenancy;
using KuyumSmart.Domain.ExchangeRates;
using KuyumSmart.Infrastructure.Data;
using KuyumSmart.Infrastructure.Services.ExchangeRates;
using KuyumSmart.Infrastructure.Tenancy;
using KuyumSmart.Tests.TestSupport;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using Serilog;
using Serilog.Core;
using Serilog.Events;
using Serilog.Extensions.Logging;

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
        // What /healthz reads: failing, and never yet read.
        Assert.NotNull(feed.FailingSince);
        Assert.Null(feed.LastReadAt);

        down = false;
        time.Advance(RateFeedWatcher.Every);
        await WaitUntilAsync(() => feed.Version == newest && feed.FailingSince is null);
        Assert.NotNull(feed.LastReadAt);
        await watcher.StopAsync(CancellationToken.None);
    }

    /// <summary>Once a second, forever: the end of the clustered key, not a MAX over a cast.</summary>
    [Fact]
    public void ThePoll_ReadsTheEndOfTheKey()
    {
        using var db = ModelOnlyContext.Create();

        var sql = RateFeedWatcher.NewestId(db).Take(1).ToQueryString();

        Assert.DoesNotContain("CAST", sql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("ORDER BY [e].[Id] DESC", sql);
    }

    /// <summary>The tag is the command's whole first line — not any SQL, and not a tag that only begins with it.</summary>
    [Fact]
    public void OnlyThePollsOwnTag_IsThePoll()
    {
        Assert.False(RateFeedPoll.Owns(new SqlCommand("SELECT TOP(1) [e].[Id] FROM [ExchangeRates] AS [e]")));
        Assert.False(RateFeedPoll.IsPoll($"-- {RateFeedPoll.Tag}-history\r\n\r\nSELECT 1"));
        Assert.False(RateFeedPoll.IsPoll($"SELECT 1 -- {RateFeedPoll.Tag}\r\n"));
    }

    /// <summary>
    /// Development logs every EF command, so the poll was a line a second. Its success is left out of the
    /// logs; another query's is not, and neither is a poll that fails — the nightly purge locks the table,
    /// the poll times out, and that line is how the lock was found. Real EF events and commands throughout:
    /// both filters rest on the text EF writes.
    /// </summary>
    [RequiresDockerFact]
    public async Task ThePollsSuccess_IsLeftOutOfTheLogs_ButOtherQueriesAndFailuresAreNot()
    {
        var all = new List<LogEvent>();
        var kept = new List<LogEvent>();
        using var logger = new LoggerConfiguration()
            .MinimumLevel.Verbose()
            .WriteTo.Sink(new Collect(all))
            .WriteTo.Logger(filtered => filtered.ExcludingRateFeedPoll().WriteTo.Sink(new Collect(kept)))
            .CreateLogger();
        using var loggerFactory = new SerilogLoggerFactory(logger);

        await using (var db = LoggedContext(loggerFactory))
        {
            await RateFeedWatcher.NewestId(db).FirstOrDefaultAsync();
            await db.ExchangeRates.CountAsync();
        }
        await PollWhileTheTableIsLockedAsync(loggerFactory);

        // The text EF ran is the text both filters read.
        var poll = Assert.Single(all, e => Logged(e, "Executed DbCommand") && RateFeedPoll.IsPoll(CommandText(e)));

        var keptCommands = kept.Where(e => Logged(e, "Executed DbCommand")).ToList();
        Assert.DoesNotContain(poll, keptCommands);
        Assert.Single(keptCommands);

        var timedOut = Assert.Single(kept, e => Logged(e, "Failed executing DbCommand"));
        Assert.True(RateFeedPoll.IsPoll(CommandText(timedOut)));
    }

    private ApplicationDbContext LoggedContext(SerilogLoggerFactory loggerFactory, int commandTimeoutSeconds = 30) =>
        new(
            new DbContextOptionsBuilder<ApplicationDbContext>()
                .UseSqlServer(fixture.ConnectionString, sql => sql.CommandTimeout(commandTimeoutSeconds))
                .UseLoggerFactory(loggerFactory)
                .Options,
            TestDataScope.Of(new FakeCurrentUser())
        );

    /// <summary>The nightly purge in miniature: the table held exclusively while the poll asks, until it times out.</summary>
    private async Task PollWhileTheTableIsLockedAsync(SerilogLoggerFactory loggerFactory)
    {
        await using var holder = new SqlConnection(fixture.ConnectionString);
        await holder.OpenAsync();
        await using var purge = (SqlTransaction)await holder.BeginTransactionAsync();
        await using (
            var lockTable = new SqlCommand(
                "SELECT COUNT(*) FROM ExchangeRates WITH (TABLOCKX, HOLDLOCK)",
                holder,
                purge
            )
        )
            await lockTable.ExecuteScalarAsync();

        await using var db = LoggedContext(loggerFactory, commandTimeoutSeconds: 1);
        await Assert.ThrowsAsync<SqlException>(() => RateFeedWatcher.NewestId(db).FirstOrDefaultAsync());
    }

    private static bool Logged(LogEvent logEvent, string message) =>
        logEvent.MessageTemplate.Text.StartsWith(message, StringComparison.Ordinal);

    private static string? CommandText(LogEvent logEvent) =>
        logEvent.Properties.TryGetValue("commandText", out var sql) && sql is ScalarValue { Value: string text }
            ? text
            : null;

    private sealed class Collect(List<LogEvent> events) : ILogEventSink
    {
        public void Emit(LogEvent logEvent) => events.Add(logEvent);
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
            .AddDataScope()
            .BuildServiceProvider()
            .GetRequiredService<IDataScopeRunner>();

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
