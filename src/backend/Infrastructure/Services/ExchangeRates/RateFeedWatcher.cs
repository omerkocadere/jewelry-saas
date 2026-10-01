using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace KuyumSmart.Infrastructure.Services.ExchangeRates;

/// <summary>
/// Reads the newest <c>ExchangeRates.Id</c> every second and moves <see cref="RateFeed"/> when it grows.
/// </summary>
/// <remarks>
/// <para><b>Why a poll.</b> An outside job writes the table and tells nobody. The newest id is the cheapest
/// question the database can answer — the end of the clustered key, one row (see <see cref="NewestId"/>) —
/// and a price change always arrives as a new row (EXCHANGE-RATE-CONTRACT.md), so a larger id is the
/// change.</para>
///
/// <para><b>A read that fails is tried again next second.</b> The first failure of a run is a warning, the
/// rest debug. While it fails nothing moves, and every cache falls back to its own short lifetime —
/// which is how the system ran before there was a watcher.</para>
///
/// <para><b>Seen by its events, not a heartbeat.</b> A successful read logs nothing — once a second it
/// buried everything else. The watcher says when it starts reading, when a run of failures begins and when
/// it ends, with how long and how many; whether it is reading right now is <c>/healthz</c>'s to say
/// (<see cref="RateFeedHealthCheck"/>).</para>
/// </remarks>
internal sealed partial class RateFeedWatcher(
    IServiceScopeFactory scopes,
    RateFeed feed,
    TimeProvider time,
    ILogger<RateFeedWatcher> logger
) : BackgroundService
{
    internal static readonly TimeSpan Every = TimeSpan.FromSeconds(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Every, time);
        var failedReads = 0;

        try
        {
            do
            {
                try
                {
                    var newest = await NewestIdAsync(stoppingToken);
                    feed.Advance(newest);

                    if (feed.FailingSince is { } since)
                        LogRecovered(logger, failedReads, since);
                    if (feed.LastReadAt is null)
                        LogStarted(logger, newest);

                    feed.Read(time.GetUtcNow());
                    failedReads = 0;
                }
                catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
                {
                    if (failedReads++ == 0)
                        LogReadFailed(logger, ex);
                    else
                        LogReadFailedAgain(logger, ex);

                    feed.Failed(time.GetUtcNow());
                }
            } while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Shutting down.
        }
    }

    private async Task<int> NewestIdAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();

        return await NewestId(db).FirstOrDefaultAsync(cancellationToken);
    }

    /// <summary>
    /// The newest id, off the end of the clustered key: <c>TOP (1) … ORDER BY Id DESC</c>, three page reads.
    /// Not <c>MaxAsync(rate =&gt; (long?)rate.Id)</c>, which is <c>MAX(CAST(Id AS bigint))</c> — measured on
    /// prod, 31 reads against 3, every second. An empty table reads 0, which moves nothing. Tagged so
    /// tracing leaves it out (<see cref="RateFeedPoll"/>).
    /// </summary>
    internal static IQueryable<int> NewestId(IApplicationDbContext db) =>
        db.ExchangeRates.TagWith(RateFeedPoll.Tag).OrderByDescending(rate => rate.Id).Select(rate => rate.Id);

    [LoggerMessage(LogLevel.Information, "Rate feed watcher is reading the rate table; newest rate id {NewestId}")]
    private static partial void LogStarted(ILogger logger, long newestId);

    [LoggerMessage(
        LogLevel.Information,
        "Rate feed watcher reads the rate table again, after {FailedReads} failed reads since {FailingSince:u}"
    )]
    private static partial void LogRecovered(ILogger logger, int failedReads, DateTimeOffset failingSince);

    [LoggerMessage(LogLevel.Warning, "Rate feed watcher could not read the newest rate; it tries again every second")]
    private static partial void LogReadFailed(ILogger logger, Exception exception);

    [LoggerMessage(LogLevel.Debug, "Rate feed watcher could not read the newest rate again")]
    private static partial void LogReadFailedAgain(ILogger logger, Exception exception);
}
