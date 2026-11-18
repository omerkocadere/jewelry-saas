using Hangfire;

namespace KuyumSmart.Infrastructure.Services.Background;

/// <summary>
/// The tenants whose turn of a per-tenant job is in its queue and not yet taken by a worker. A dispatcher gives such a
/// tenant no second turn: when the workers cannot get through every tenant before the next dispatch, the queue would
/// otherwise grow by every tenant each time, and each tenant run turn after turn as its stale jobs came up.
/// </summary>
internal static class WaitingTenantTurns
{
    /// <param name="method">The job's per-tenant method; its first argument is the tenant.</param>
    public static HashSet<int> In<TJob>(JobStorage storage, string queue, string method)
    {
        var monitoring = storage.GetMonitoringApi();
        var count = (int)Math.Min(monitoring.EnqueuedCount(queue), int.MaxValue);
        if (count == 0)
            return [];

        return
        [
            .. monitoring
                .EnqueuedJobs(queue, 0, count)
                .Select(entry => entry.Value?.Job)
                .Where(job => job?.Type == typeof(TJob) && job.Method.Name == method)
                .Select(job => (int)job!.Args[0]),
        ];
    }
}
