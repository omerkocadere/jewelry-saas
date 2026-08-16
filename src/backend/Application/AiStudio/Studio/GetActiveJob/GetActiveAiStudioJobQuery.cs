using KuyumSmart.Application.AiStudio.Studio.Common;
using KuyumSmart.Application.Common.Interfaces.AiStudio;
using KuyumSmart.Domain.AiStudio.Studio;

namespace KuyumSmart.Application.AiStudio.Studio.GetActiveJob;

/// <summary>
/// Returns the caller's in-flight render job, or null when they have none. This is the studio page's recovery
/// path: the job id lives only in the browser's memory once a render is submitted, so a refresh, a new tab or an
/// app restart leaves the user staring at a blank create screen while their credits are already spent and the
/// job is still running. There is no other way back — <c>jobs/{id}</c> needs the id that was just lost, and the
/// library only lists finished assets, which an in-flight job has none of.
/// <para>
/// Scoped to the CALLER, not the tenant: two people in the same store can render at once, and a colleague's job
/// appearing on your screen (with their result landing in your view) would be worse than showing nothing. The
/// global tenant filter still applies on top.
/// </para>
/// Not cached, for the same reason as <see cref="GetJob.GetAiStudioJobQuery"/>: the status moves outside the
/// command pipeline while the processor runs, so a live read is the only correct one.
/// </summary>
public sealed record GetActiveAiStudioJobQuery : IQuery<AiStudioJobDto?>, ITenantScoped;

internal sealed class GetActiveAiStudioJobQueryHandler(
    IApplicationDbContext dbContext,
    IAiStudioAssetService assets,
    ICurrentUser currentUser,
    TimeProvider timeProvider,
    ILocalizer localizer
) : IQueryHandler<GetActiveAiStudioJobQuery, AiStudioJobDto?>
{
    public async Task<Result<AiStudioJobDto?>> Handle(
        GetActiveAiStudioJobQuery request,
        CancellationToken cancellationToken
    )
    {
        // No user id means no way to scope the read; an anonymous caller cannot own a job. Empty, not an error.
        if (currentUser.UserId is not { } userId)
            return Result.Success<AiStudioJobDto?>(null);

        var dto = await dbContext
            .AiStudioJobs.AsNoTracking()
            // "A job the processor still owns" — mirrors AiStudioJobRunner's own re-entrancy guard rather than
            // whitelisting today's step names, so a future processing status is picked up automatically instead
            // of silently breaking recovery. Completed/Failed are terminal; AwaitingSource means create was
            // interrupted mid-upload, so it can never be processed at all. Tenant filter is applied globally.
            .Where(job =>
                job.CreatedBy == userId
                && job.Status != AiStudioJobStatus.Completed
                && job.Status != AiStudioJobStatus.Failed
                && job.Status != AiStudioJobStatus.AwaitingSource
            )
            // Past its budget means stranded, not running — the sweeper is about to fail it. Presenting one
            // would put a spinner on screen that never resolves, a worse answer than the empty create screen
            // this query exists to replace. Same rule the sweeper hunts by, read from one place so the screen
            // and the sweeper can never disagree about which jobs are still alive.
            .Where(AiStudioJob.WithinBudget(timeProvider.GetUtcNow()))
            // Newest first: a user can queue a second render before the first finishes, and the one they are
            // waiting to see is the one they just submitted.
            .OrderByDescending(job => job.Created)
            .Select(AiStudioJobProjection.ToDto)
            .FirstOrDefaultAsync(cancellationToken);

        return Result.Success(dto is null ? null : AiStudioJobProjection.Present(dto, assets, localizer));
    }
}
