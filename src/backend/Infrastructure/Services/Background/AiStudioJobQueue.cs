using Hangfire;
using KuyumSmart.Application.Common.Interfaces.AiStudio;

namespace KuyumSmart.Infrastructure.Services.Background;

/// <summary>
/// Hangfire-backed <see cref="IAiStudioJobQueue"/>. Enqueues a durable fire-and-forget job; Hangfire persists
/// it to SQL Server, so it survives an app restart and is dequeued by exactly one worker across all instances.
/// </summary>
public sealed class AiStudioJobQueue(IBackgroundJobClient backgroundJobs) : IAiStudioJobQueue
{
    public void Enqueue(int jobId) =>
        // Hangfire serializes the call by job id and substitutes a real CancellationToken at execution time.
        backgroundJobs.Enqueue<IAiStudioJobRunner>(runner =>
            runner.RunAsync(jobId, false, CancellationToken.None)
        );

    public void EnqueueRedelivery(int jobId) =>
        backgroundJobs.Enqueue<IAiStudioJobRunner>(runner =>
            runner.RunAsync(jobId, true, CancellationToken.None)
        );
}
