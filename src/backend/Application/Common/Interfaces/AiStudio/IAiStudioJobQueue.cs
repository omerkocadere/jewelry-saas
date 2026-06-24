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
}
