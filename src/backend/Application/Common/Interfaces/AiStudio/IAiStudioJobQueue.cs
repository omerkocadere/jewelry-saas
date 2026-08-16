namespace KuyumSmart.Application.Common.Interfaces.AiStudio;

/// <summary>
/// Enqueues a created render job for durable background processing. Keeps the Application layer free of the
/// concrete background-job library — the Infrastructure implementation wraps the job scheduler (Hangfire).
/// </summary>
/// <remarks>
/// The job must already be persisted and promoted to <c>Queued</c> before enqueueing, since only its id is
/// passed; the background runner reloads it fresh. Enqueue after the final <c>SaveChangesAsync</c> so the
/// worker (which may pick the job up on another instance immediately) always sees a committed row.
/// </remarks>
public interface IAiStudioJobQueue
{
    /// <summary>Schedules the render job identified by <paramref name="jobId"/> for background execution.</summary>
    void Enqueue(int jobId);

    /// <summary>
    /// Re-schedules a job the sweeper believes was never delivered — the row committed but its queue entry did
    /// not, so nothing would ever pick it up.
    /// <para>Separate from <see cref="Enqueue"/> because the runner MUST be able to tell the two apart. A job
    /// sitting <c>Queued</c> past its budget looks identical whether its queue entry was lost or the worker pool
    /// is simply saturated, and only the first deserves to be cancelled — cancelling the second destroys a
    /// healthy render the jeweler already paid for.</para>
    /// </summary>
    void EnqueueRedelivery(int jobId);
}
