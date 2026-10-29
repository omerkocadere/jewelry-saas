using KuyumSmart.Application.Common.Interfaces.AiStudio;
using KuyumSmart.Application.Common.Interfaces.Tenancy;
using KuyumSmart.Domain.AiStudio.Studio;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace KuyumSmart.Infrastructure.Services.Background;

/// <summary>
/// Re-delivers AI Studio jobs that the background queue will never deliver again, so none can sit unfinished
/// forever.
/// </summary>
/// <remarks>
/// Hangfire is SQL-backed, so an enqueued job normally recovers on its own — a graceful stop re-queues it and a
/// crash makes it visible again after the storage's invisibility timeout, at which point
/// <see cref="AiStudioJobRunner"/>'s re-entrancy guard resolves it. One window escapes that entirely: the job row
/// and the Hangfire entry are two separate writes (<c>SaveChangesAsync</c> then <c>IAiStudioJobQueue.Enqueue</c>),
/// so a process death between them leaves a committed job with no queue entry at all. Nothing else in the system
/// will ever look at it again — the render the tenant asked for silently never happens.
/// <para>
/// This service only ever RE-ENQUEUES — it carries no policy of its own and never fails, refunds or deletes
/// anything. It cannot: nothing in the schema records whether a job reached the queue, so all it can honestly
/// say is "this row is unfinished and old, look at it again." <see cref="AiStudioJobRunner"/>'s guards decide
/// what that means — a job stranded mid-pipeline is failed and refunded, one that never started is failed with
/// nothing to refund — through the single compensation path that already exists. Keeping every outcome on that
/// one path is the point; a copy here would be a second place to maintain credit logic.
/// </para>
/// Singleton <see cref="BackgroundService"/> on a short tick, plus one sweep at startup — the jobs this
/// exists for are stranded by a process that died, so the interesting backlog is always waiting at boot. Each
/// sweep takes a scoped <see cref="IApplicationDbContext"/> from a platform child scope
/// (<see cref="IDataScopeRunner"/>; DbContext is Scoped and cannot be injected into a singleton) and bypasses the
/// tenant filter — there is no current user on a
/// background thread, so otherwise no row would ever be returned. Failures are caught and logged per sweep so a
/// transient DB hiccup never tears down the host.
/// </remarks>
public sealed partial class AiStudioJobSweeper(
    IDataScopeRunner scopes,
    TimeProvider timeProvider,
    ILogger<AiStudioJobSweeper> logger
) : BackgroundService
{
    // A job surfaces at its budget plus up to one interval, so the tick is half of the tightest budget
    // (AiStudioJob.UnclaimedAfter) — anything coarser would dominate the very bound it is meant to enforce and
    // put the jeweler back in front of a spinner. Cheap enough to run this often because
    // AiStudioJobConfiguration's filtered index holds only unfinished jobs (see it): each sweep is a seek over
    // a handful of rows, not a scan of every job ever rendered.
    private static readonly TimeSpan SweepInterval = TimeSpan.FromMinutes(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await SweepAsync(stoppingToken);

        using var timer = new PeriodicTimer(SweepInterval, timeProvider);
        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
                await SweepAsync(stoppingToken);
        }
        catch (OperationCanceledException)
        {
            // Graceful shutdown — host is stopping.
        }
    }

    /// <summary>Job ids this sweeper has already re-delivered, so a job that stays stranded is not re-queued on
    /// every tick. Only ever added to; the set is bounded by how many jobs actually strand in one process
    /// lifetime, which is a fault count, not a throughput count.</summary>
    private readonly HashSet<int> redelivered = [];

    internal async Task SweepAsync(CancellationToken cancellationToken)
    {
        try
        {
            await scopes.InPlatformAsync(services => RedeliverStrandedAsync(services, cancellationToken));
        }
        catch (OperationCanceledException)
        {
            // Shutdown in progress — bubble up to ExecuteAsync.
            throw;
        }
        catch (Exception ex)
        {
            LogSweepFailed(ex);
        }
    }

    private async Task RedeliverStrandedAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        var dbContext = services.GetRequiredService<IApplicationDbContext>();
        var jobQueue = services.GetRequiredService<IAiStudioJobQueue>();

        // Ids only — re-delivery needs nothing else, and the runner reloads the job fresh anyway.
        // Completed/Failed are terminal; everything else is still outstanding, which mirrors the runner's
        // own guard rather than listing today's step names (a future processing status is covered for free).
        // The age each of those is judged against comes from AiStudioJob.PastBudget, which charges a job
        // waiting for delivery a much shorter budget than one already rendering.
        var strandedIds = await dbContext
            .AiStudioJobs.AsNoTracking()
            .IgnoreQueryFilters()
            // ONLY the two pre-queue states. A job that reached Validating or beyond was demonstrably
            // delivered, so its recovery belongs to Hangfire's invisibility timeout, not to an age-based
            // sweep — and re-delivering it would ask the runner to judge a job another worker may be
            // actively rendering. The runner refuses that anyway, but not enqueueing it keeps the recovery
            // path from adding load to the saturated queue that usually caused the delay.
            .Where(job => job.Status == AiStudioJobStatus.Queued || job.Status == AiStudioJobStatus.AwaitingSource)
            .Where(AiStudioJob.PastBudget(timeProvider.GetUtcNow()))
            .Select(job => job.Id)
            .ToListAsync(cancellationToken);

        if (strandedIds.Count == 0)
            return;

        // Re-deliver each stranded job ONCE. Without this the sweep re-queues the same id on every tick, and
        // the case where a job lingers is usually a saturated worker pool — so the recovery mechanism would
        // pile more entries onto the very queue whose backlog it is reacting to, each of which still has to be
        // dequeued and run just to discover the job is already terminal.
        //
        // In-memory, deliberately: a restart is exactly when re-delivering once more is the right answer,
        // since a queue entry lost to that restart is the fault this sweeper exists to repair.
        var sent = 0;
        foreach (var jobId in strandedIds)
        {
            if (redelivered.Contains(jobId))
                continue;

            // Marked only AFTER the enqueue succeeds. Marking first is what a Where(set.Add) does, and it
            // loses the job outright if Hangfire or its SQL store hiccups mid-loop: the id is remembered as
            // "already re-delivered" while no queue entry was ever written, so the next tick skips it and the
            // job stays stranded forever — the exact fault this sweep exists to repair.
            jobQueue.EnqueueRedelivery(jobId);
            redelivered.Add(jobId);
            sent++;
        }

        if (sent > 0)
            LogStrandedJobsRequeued(sent);
    }

    [LoggerMessage(
        LogLevel.Warning,
        "AiStudioJobSweeper: re-queued {Count} stranded AI Studio job(s) past their budget; the runner will fail each one, refunding where a charge landed."
    )]
    private partial void LogStrandedJobsRequeued(int count);

    [LoggerMessage(LogLevel.Warning, "AiStudioJobSweeper sweep failed; will retry on next tick.")]
    private partial void LogSweepFailed(Exception exception);
}
