using Hangfire;

namespace KuyumSmart.Infrastructure.Services.Background;

/// <summary>
/// The shops whose turn of a per-shop job is in its queue and not yet taken by a worker. A dispatcher gives such a shop
/// no second turn: when the workers cannot get through every shop before the next dispatch, the queue would otherwise
/// grow by every shop each time, and each shop run turn after turn as its stale jobs came up.
/// </summary>
internal static class WaitingShopTurns
{
    /// <param name="method">The job's per-shop method; its first argument is the shop.</param>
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
