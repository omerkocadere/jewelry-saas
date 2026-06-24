using Hangfire;
using KuyumSmart.Application.Common.Interfaces.AiStudio;
using KuyumSmart.Domain.AiStudio.Studio;
using KuyumSmart.Infrastructure.Data;
using KuyumSmart.Infrastructure.Services.AiStudio;
using Microsoft.Extensions.DependencyInjection;

namespace KuyumSmart.Infrastructure.Services.Background;

/// <summary>Background render execution for a single AI Studio job. Invoked by Hangfire (one job per enqueue).</summary>
public interface IAiStudioJobRunner
{
    Task RunAsync(int jobId, CancellationToken cancellationToken);
}

/// <summary>
/// Drives one queued AI Studio render job to completion: validate → remove background → charge credits →
/// render N variations → persist library assets. Invoked once per Hangfire job enqueue.
/// </summary>
/// <remarks>
/// Hangfire resolves this from a per-job DI scope, so the injected <see cref="ApplicationDbContext"/> and
/// providers are scoped to this execution. <see cref="AutomaticRetryAttribute"/> is set to 0 attempts because
/// credit charging is forward-only; an interrupted job is detected via the re-entrancy guard and failed cleanly
/// with a refund so the tenant can re-create it.
/// </remarks>
[AutomaticRetry(Attempts = 0)]
public sealed partial class AiStudioJobRunner(
    ApplicationDbContext dbContext,
    IAiImageProvider provider,
    IAiStudioAssetService assets,
    IAiStudioCreditService credits,
    IServiceScopeFactory scopeFactory,
    TimeProvider timeProvider,
    ILogger<AiStudioJobRunner> logger
) : IAiStudioJobRunner
{
    public async Task RunAsync(int jobId, CancellationToken cancellationToken)
    {
        // Reload fresh (bypass the tenant filter — no current user on the background thread).
        var job = await dbContext
            .AiStudioJobs.IgnoreQueryFilters()
            .FirstOrDefaultAsync(j => j.Id == jobId, cancellationToken);

        if (job is null)
        {
            LogJobMissing(jobId);
            return;
        }

        // Idempotent re-delivery: a terminal job has already been handled — nothing to do.
        if (job.Status is AiStudioJobStatus.Completed or AiStudioJobStatus.Failed)
            return;

        // Re-entrancy guard: a non-Queued, non-terminal job means a previous attempt was interrupted mid-flight
        // (worker crash/shutdown). The forward-only lifecycle can't safely resume partial state, so fail it
        // cleanly and refund any charge.
        if (job.Status != AiStudioJobStatus.Queued)
        {
            LogJobInterrupted(job.Id, job.TenantId, job.Status.ToString());
            await FailJobAsync(
                jobId,
                $"[interrupted] {AiStudioErrors.RenderInterrupted.Code}: {AiStudioErrors.RenderInterrupted.DeveloperMessage}",
                cancellationToken
            );
            return;
        }

        try
        {
            await RenderAsync(job, cancellationToken);
            LogJobCompleted(job.Id, job.TenantId, job.VariationCount);
        }
        catch (OperationCanceledException)
        {
            // Host is stopping. Propagate so Hangfire re-queues the job; the guard above fails it on next pickup.
            throw;
        }
        catch (Exception ex)
        {
            // Business/provider failure: record it on the job and refund. Not rethrown — this is a handled
            // domain outcome, not an infrastructure error, so it should not pollute Hangfire's failed-jobs list.
            LogJobFailed(ex, job.Id, job.TenantId);
            await FailJobAsync(jobId, ex.Message, cancellationToken);
        }
    }

    private async Task RenderAsync(AiStudioJob job, CancellationToken cancellationToken)
    {
        // 0. Resolve the render spec from the job's preset. The preset is validated at job creation and
        //    is delete-restricted, so it must still exist; treat a missing one as a hard render failure.
        var preset =
            await dbContext
                .AiStudioPresets.AsNoTracking()
                .FirstOrDefaultAsync(p => p.Id == job.PresetId, cancellationToken)
            ?? throw new InvalidOperationException($"AiStudio.Render.PresetMissing: preset {job.PresetId} not found.");

        var spec = PromptComposer.Compose(preset);

        // 1. Validating — get a presigned URL for the stored source. Guard against a keyless job
        //    (defensive: a bug in the create flow could enqueue a job without a SourceImageKey).
        //    No credits are charged yet, so there is nothing to refund.
        EnsureSuccess(job.StartValidating());
        await dbContext.SaveChangesAsync(cancellationToken);

        if (string.IsNullOrEmpty(job.SourceImageKey))
            throw new InvalidOperationException(
                $"[source-download] {AiStudioErrors.SourceImageMissing.Code}: {AiStudioErrors.SourceImageMissing.DeveloperMessage}"
            );

        // Presigned S3 URL (15 min TTL): fal.ai fetches the source directly — the server never downloads it.
        var sourceUrl = assets.GetExternalDownloadUrl(job.SourceImageKey);

        // 2. RemovingBackground.
        EnsureSuccess(job.StartBackgroundRemoval());
        await dbContext.SaveChangesAsync(cancellationToken);

        var cleaned = await provider.RemoveBackgroundAsync(sourceUrl, cancellationToken);
        EnsureSuccess(cleaned); // DeveloperMessage already names the step; no redundant prefix needed.
        await using var cleanedSource = cleaned.Value;

        // 3. Charge credits (1 per variation) now that the costly steps are about to run. Consume first,
        //    then record the charge on the job so a refund is possible if rendering fails afterwards.
        var consume = await credits.ConsumeAsync(
            job.TenantId,
            job.VariationCount,
            ConsumeRef(job.Id),
            cancellationToken
        );
        EnsureSuccess(consume, "credit-charge");

        // CreditWalletService.RetryOnConcurrencyAsync calls dbContext.ChangeTracker.Clear() between lot-conflict
        // retries. Both services share this scoped DbContext, so that Clear detaches every entity being tracked
        // here — including `job`. A mutation on a detached entity is silently dropped by SaveChanges. Re-fetch
        // into a distinct variable so the original `job` reference (used above for pre-charge reads) and the
        // newly tracked entity are never confused.
        // (DB status is already RemovingBackground from the SaveChanges above.)
        var trackedJob = await dbContext
            .AiStudioJobs.IgnoreQueryFilters()
            .FirstAsync(j => j.Id == job.Id, cancellationToken);

        EnsureSuccess(trackedJob.StartRendering(trackedJob.VariationCount));
        trackedJob.ComposedPrompt = spec.Prompt.Truncate(2000); // audit only — spec.Prompt goes to the provider unmodified
        await dbContext.SaveChangesAsync(cancellationToken);

        // 4. Generate the variations and persist each as a library asset.
        var variations = await provider.GenerateVariationsAsync(
            cleanedSource,
            trackedJob.VariationCount,
            spec,
            cancellationToken
        );
        EnsureSuccess(variations); // DeveloperMessage already names the step; no redundant prefix needed.

        // Track how far the loop has progressed so the outer finally can dispose only the streams that
        // were never started. Each iteration's inner finally owns disposal of that iteration's stream;
        // disposeFromIndex advances past it so the outer finally skips it — no double-dispose.
        var disposeFromIndex = 0;
        try
        {
            for (var i = 0; i < variations.Value.Count; i++)
            {
                var webp = variations.Value[i];
                disposeFromIndex = i + 1; // this stream is now owned by the inner finally below
                try
                {
                    // Variations are numbered 1..N for the user; the loop index is converted to that ordinal
                    // exactly once, here at the producer, so every downstream consumer (S3 key, DB row,
                    // filename, frontend) reads the value verbatim with no further +1 adjustment.
                    var variationNumber = i + 1;
                    var upload = await assets.UploadVariationAsync(
                        trackedJob.TenantId,
                        trackedJob.Id,
                        variationNumber,
                        webp,
                        cancellationToken
                    );
                    EnsureSuccess(upload, $"upload-variation[{variationNumber}]");

                    dbContext.AiStudioAssets.Add(
                        new AiStudioAsset
                        {
                            TenantId = trackedJob.TenantId,
                            JobId = trackedJob.Id,
                            AssetKey = upload.Value,
                            VariationNumber = variationNumber,
                        }
                    );
                }
                finally
                {
                    await webp.DisposeAsync();
                }
            }
        }
        finally
        {
            // Dispose streams the loop never reached (e.g. an upload threw before iteration i was started).
            for (var i = disposeFromIndex; i < variations.Value.Count; i++)
                await variations.Value[i].DisposeAsync();
        }

        // 5. Completed.
        EnsureSuccess(trackedJob.Complete(timeProvider.GetUtcNow()));
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    /// <summary>
    /// Marks the job failed and refunds any credits already charged. Uses a fresh scope/DbContext so a
    /// half-applied tracked state from the failed render attempt can't corrupt the failure write.
    /// </summary>
    private async Task FailJobAsync(int jobId, string reason, CancellationToken cancellationToken)
    {
        try
        {
            using var scope = scopeFactory.CreateScope();
            var freshDb = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var freshCredits = scope.ServiceProvider.GetRequiredService<IAiStudioCreditService>();

            var fresh = await freshDb
                .AiStudioJobs.IgnoreQueryFilters()
                .FirstOrDefaultAsync(j => j.Id == jobId, cancellationToken);

            if (fresh is null || fresh.Status is AiStudioJobStatus.Completed or AiStudioJobStatus.Failed)
                return;

            // Refund from the ledger, not fresh.CreditsCharged: the charge may have been consumed and committed
            // while the job's CreditsCharged write never landed (separate SaveChanges). RefundConsumedAsync nets
            // consumption against any prior refund for this job — authoritative and idempotent.
            var refund = await freshCredits.RefundConsumedAsync(
                fresh.TenantId,
                ConsumeRef(fresh.Id),
                RefundRef(fresh.Id),
                cancellationToken
            );
            if (refund.IsFailure)
                LogRefundFailed(fresh.Id, fresh.TenantId, fresh.CreditsCharged);

            // Truncate to the column limit (1024) so an oversized exception message can't break the save.
            var failResult = fresh.Fail(reason.Truncate(1024), timeProvider.GetUtcNow());
            if (failResult.IsSuccess)
                await freshDb.SaveChangesAsync(cancellationToken);

            // Best-effort: remove any objects the failed attempt wrote (source + partial variation uploads).
            // Their DB rows were never committed, so nothing else will ever reference or clean them.
            // DeleteJobAssetsAsync swallows its own storage faults internally, so if S3 cleanup fails it never
            // reaches the outer catch — preventing a cleanup-only failure from logging as LogFailHandlingFailed
            // and falsely implying the whole FailJobAsync (refund + DB write) broke.
            await assets.DeleteJobAssetsAsync(fresh.TenantId, fresh.Id, fresh.VariationCount, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            LogFailHandlingFailed(ex, jobId);
        }
    }

    private static void EnsureSuccess(Result result, string? step = null)
    {
        if (result.IsFailure)
        {
            var prefix = step is null ? string.Empty : $"[{step}] ";
            throw new InvalidOperationException($"{prefix}{result.Error.Code}: {result.Error.DeveloperMessage}");
        }
    }

    // Ledger correlation references. Kept in one place so the consume entry and its matching refund entry
    // always agree — RefundConsumedAsync nets one against the other.
    private static string ConsumeRef(int jobId) => $"ai-studio-job:{jobId}";

    private static string RefundRef(int jobId) => $"ai-studio-job-refund:{jobId}";

    [LoggerMessage(LogLevel.Warning, "AiStudioJobRunner: job {JobId} not found; nothing to render.")]
    private partial void LogJobMissing(int jobId);

    [LoggerMessage(
        LogLevel.Warning,
        "AiStudioJobRunner: job {JobId} (tenant {TenantId}) re-delivered while in {Status}; failing as interrupted."
    )]
    private partial void LogJobInterrupted(int jobId, int tenantId, string status);

    [LoggerMessage(
        LogLevel.Information,
        "AiStudioJobRunner: completed job {JobId} (tenant {TenantId}, {VariationCount} variation(s))."
    )]
    private partial void LogJobCompleted(int jobId, int tenantId, int variationCount);

    [LoggerMessage(LogLevel.Warning, "AiStudioJobRunner: job {JobId} (tenant {TenantId}) failed; marking Failed.")]
    private partial void LogJobFailed(Exception exception, int jobId, int tenantId);

    [LoggerMessage(
        LogLevel.Error,
        "AiStudioJobRunner: refund of {Credits} credit(s) for failed job {JobId} (tenant {TenantId}) failed; manual reconciliation needed."
    )]
    private partial void LogRefundFailed(int jobId, int tenantId, int credits);

    [LoggerMessage(LogLevel.Error, "AiStudioJobRunner: failure handling for job {JobId} threw.")]
    private partial void LogFailHandlingFailed(Exception exception, int jobId);
}
