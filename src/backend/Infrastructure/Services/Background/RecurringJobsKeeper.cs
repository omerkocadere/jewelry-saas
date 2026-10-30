using Hangfire;
using Microsoft.Extensions.Hosting;

namespace KuyumSmart.Infrastructure.Services.Background;

/// <summary>
/// Registers the recurring jobs — at startup, and again every few minutes — and runs the credit sweep once at startup.
/// </summary>
/// <remarks>
/// <para><b>Why again and again.</b> Hangfire switches a recurring job off when the scheduler of a server that cannot load
/// it — older code sharing the database, as a test site does — fails to schedule it five times running; only a new
/// registration switches it back on (<c>RecurringJobManager.AddOrUpdate</c> reschedules a job carrying an error).
/// Registered once, the job stayed off until someone restarted the app. Registered every <see cref="Every"/>, it is
/// back within minutes on its own. A registration that changes nothing writes nothing.</para>
/// <para>Jobs are registered by their own types: Hangfire reads their filter attributes off that type.</para>
/// </remarks>
internal sealed class RecurringJobsKeeper(
    IRecurringJobManager recurringJobs,
    IBackgroundJobClient jobs,
    ILogger<RecurringJobsKeeper> logger
) : BackgroundService
{
    private static readonly TimeSpan Every = TimeSpan.FromMinutes(5);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // The daily sweep's one immediate run catches credit lots that lapsed while the app was down.
        jobs.Enqueue<CreditExpirySweeper>(sweeper => sweeper.SweepAsync(CancellationToken.None));

        // The freeze list arrives at startup without waiting for the night's run, and the first run screens every open account.
        jobs.Enqueue<FreezeListRefreshJob>(job => job.RunAsync(CancellationToken.None));

        using var timer = new PeriodicTimer(Every);
        do
        {
            try
            {
                Register();
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                logger.LogWarning(exception, "Could not register the recurring jobs; trying again in {Every}", Every);
            }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    private void Register()
    {
        // Daily credit-lot expiry — one execution across all instances, unlike a per-instance BackgroundService.
        recurringJobs.AddOrUpdate<CreditExpirySweeper>(
            CreditExpirySweeper.RecurringJobId,
            sweeper => sweeper.SweepAsync(CancellationToken.None),
            Cron.Daily
        );

        // Automatic invoicing of the tenants' online orders, on its own queue.
        recurringJobs.AddOrUpdate<InvoiceAutoIssueJob>(
            InvoiceAutoIssueJob.RecurringJobId,
            InvoiceAutoIssueJob.Queue,
            job => job.DispatchAsync(CancellationToken.None),
            InvoiceAutoIssueJob.Schedule
        );

        // The order-tracking panel's web shops, every two minutes, on their own queue.
        recurringJobs.AddOrUpdate<OrderTrackingSyncJob>(
            OrderTrackingSyncJob.RecurringJobId,
            OrderTrackingSyncJob.Queue,
            job => job.DispatchAsync(CancellationToken.None),
            OrderTrackingSyncJob.Schedule
        );

        // MASAK's freeze list once a day, and the open accounts screened against each new version of it.
        recurringJobs.AddOrUpdate<FreezeListRefreshJob>(
            FreezeListRefreshJob.RecurringJobId,
            job => job.RunAsync(CancellationToken.None),
            FreezeListRefreshJob.Schedule
        );
    }
}
