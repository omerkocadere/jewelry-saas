using Hangfire;
using KuyumSmart.Application.AiStudio.Studio.Rendering;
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
    ISceneComposer composer,
    IAiStudioAssetService assets,
    IAiStudioCreditService credits,
    IServiceScopeFactory scopeFactory,
    TimeProvider timeProvider,
    IOptionsMonitor<AiStudioOptions> options,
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
                $"[interrupted] {AiStudioErrors.RenderInterrupted.Code}: {AiStudioErrors.RenderInterrupted.DeveloperMessage}"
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
            await FailJobAsync(jobId, ex.Message);
        }
    }

    private async Task RenderAsync(AiStudioJob job, CancellationToken cancellationToken)
    {
        // 0. Resolve the render spec from the job's preset. The preset is validated at job creation and
        //    is delete-restricted, so it must still exist; treat a missing one as a hard render failure.
        var preset = await dbContext
            .AiStudioPresets.AsNoTracking()
            .FirstOrDefaultAsync(p => p.Id == job.PresetId, cancellationToken);
        if (preset is null)
        {
            var error = AiStudioErrors.PresetMissing(job.PresetId);
            throw new InvalidOperationException($"[preset] {error.Code}: {error.DeveloperMessage}");
        }

        // Resolve the channel recipe ONCE (shared by every variation): output shape/size, quality tier,
        // credit cost, and the per-tier fal model. Single source of truth so the charge, the provider request and
        // the recorded asset metadata all agree. Channel defaults to Square (Social) until the create flow sets it.
        var channelDef = AiStudioChannels.Definition(job.Channel);
        // Live read (IOptionsMonitor.CurrentValue): the per-tier model id is resolved fresh per job, so changing
        // SocialModelId/PremiumModelId in appsettings.json takes effect on the next render without an app restart.
        var modelId = options.CurrentValue.FalAi.ModelForTier(channelDef.Tier);

        var reproduce = await LoadReproduceRecipeAsync(job, cancellationToken);

        // Compose N genuinely-different variation prompts (jewelry intelligence + variety + guardrails). Each
        // RenderVariation carries its own prompt/seed/recipe; model + output size are shared via the spec.
        var brief = new SceneBrief(
            new PresetBrief(preset.Key, preset.Group, preset.Surface, preset.Lighting, preset.Mood, preset.Avoid),
            job.Channel,
            job.VariationCount,
            job.ShotType,
            job.UserDirection,
            job.SeasonalTheme,
            Reproduce: reproduce
        );
        var composed = composer.Compose(brief);

        var specs = composed
            .Select(v => new RenderSpec(
                v.Prompt,
                v.Seed,
                modelId,
                channelDef.Width,
                channelDef.Height,
                channelDef.Tier
            ))
            .ToList();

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
        // Charge credits = variationCount × per-channel cost (Social=1, Premium=2). With the default Square
        // channel this equals VariationCount, so behavior is unchanged until channel selection lands (Dilim 3).
        var totalCredits = job.VariationCount * channelDef.CreditCost;
        var consume = await credits.ConsumeAsync(job.TenantId, totalCredits, ConsumeRef(job.Id), cancellationToken);
        EnsureSuccess(consume, "credit-charge");

        // The wallet runs on its own isolated DbContext (see CreditWalletService), so charging credits no longer
        // touches our change tracker — `job` stays attached and is the single reference used through to Complete.
        EnsureSuccess(job.StartRendering(totalCredits));
        await dbContext.SaveChangesAsync(cancellationToken);

        // 4. Render the variations (one per spec, concurrently) and persist each as a library asset. Single cleaned
        // product today; the input list seam carries a style reference / multiple products later with no provider change.
        var variations = await provider.GenerateVariationsAsync([cleanedSource], specs, cancellationToken);
        EnsureSuccess(variations); // DeveloperMessage already names the step; no redundant prefix needed.
        await PersistVariationsAsync(
            job,
            variations.Value,
            composed,
            new VariationStamp(modelId, preset.Key, channelDef.Tier),
            cancellationToken
        );

        // 5. Completed.
        EnsureSuccess(job.Complete(timeProvider.GetUtcNow()));
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    /// <summary>
    /// Recipe-reuse ("generate in the style of this image"): when the job reproduces a previous render, load that
    /// asset's recipe so the composer can pin its scene dimensions onto the new product. Bypasses the tenant filter
    /// (the runner has no tenant context) but re-scopes by <c>TenantId</c> as defence-in-depth, so a stale or forged
    /// <c>SourceRecipeAssetId</c> can never read another tenant's recipe. A null/garbage recipe degrades gracefully
    /// to a normal, freshly-sampled render.
    /// </summary>
    private async Task<RenderRecipe?> LoadReproduceRecipeAsync(AiStudioJob job, CancellationToken cancellationToken)
    {
        if (job.SourceRecipeAssetId is not int sourceAssetId)
            return null;

        var sourceRecipeJson = await dbContext
            .AiStudioAssets.IgnoreQueryFilters()
            .AsNoTracking()
            .Where(a => a.Id == sourceAssetId && a.TenantId == job.TenantId)
            .Select(a => a.RecipeJson)
            .SingleOrDefaultAsync(cancellationToken);

        var recipe = RenderRecipe.FromJson(sourceRecipeJson);
        // A reproduce job was explicitly requested (SourceRecipeAssetId set) but its recipe is gone or unreadable
        // (asset deleted between create and render, or null/garbage RecipeJson). We degrade to a fresh sample so the
        // render still succeeds, but log it: the tenant paid expecting the source's look, so a silent generic render
        // is a quality miss worth surfacing (north-star).
        if (recipe is null)
            LogReproduceRecipeUnavailable(job.Id, job.TenantId, sourceAssetId);
        return recipe;
    }

    /// <summary>
    /// Persists the produced variations: uploads them to S3 <b>concurrently</b> (independent PUTs of small WebP
    /// buffers), then records each library-asset row <b>sequentially</b> (EF's <c>ChangeTracker</c> is not
    /// thread-safe), pairing output <c>i</c> with composed plan entry <c>i</c> for provenance. The runner owns every
    /// produced stream, so a single finally disposes them all exactly once — on success and on any failure alike
    /// (they are small in-memory WebP buffers, so holding the set until this returns is negligible).
    /// </summary>
    private async Task PersistVariationsAsync(
        AiStudioJob job,
        IReadOnlyList<Stream> produced,
        IReadOnlyList<RenderVariation> composed,
        VariationStamp stamp,
        CancellationToken cancellationToken
    )
    {
        try
        {
            // Contract guard: the provider returns exactly one output per spec, in order (IAiImageProvider), and
            // composed is 1:1 with the specs — so composed[i] is always in range. Assert it (throwing inside the try
            // so the finally still disposes) to turn any future provider drift into a clean, refunded failure rather
            // than an IndexOutOfRange after credits are already charged.
            if (produced.Count != composed.Count)
                throw new InvalidOperationException(
                    $"[render] provider returned {produced.Count} image(s) for {composed.Count} spec(s)."
                );

            // Phase 1 — upload every variation to S3 CONCURRENTLY: each is an independent PUT, so N uploads finish in
            // roughly one upload's wall-time instead of the sum. Task order == index, so assetKeys[i] is the key for
            // produced[i]. Variations are numbered 1..N for the user; index + 1 is that ordinal, read verbatim by
            // every downstream consumer (S3 key, DB row, filename, frontend). A failed upload throws here (after
            // Task.WhenAll lets the siblings finish) → the job fails and FailJobAsync cleans up any uploaded objects.
            var assetKeys = await Task.WhenAll(
                Enumerable
                    .Range(0, produced.Count)
                    .Select(async i =>
                    {
                        var upload = await assets.UploadVariationAsync(
                            job.TenantId,
                            job.Id,
                            i + 1,
                            produced[i],
                            cancellationToken
                        );
                        EnsureSuccess(upload, $"upload-variation[{i + 1}]");
                        return upload.Value;
                    })
            );

            // Phase 2 — record the library rows SEQUENTIALLY: EF Core's ChangeTracker is not thread-safe, and these
            // are instant in-memory Adds (the single SaveChanges happens later, after this method returns).
            for (var i = 0; i < assetKeys.Length; i++)
            {
                var v = composed[i];
                dbContext.AiStudioAssets.Add(
                    new AiStudioAsset
                    {
                        TenantId = job.TenantId,
                        JobId = job.Id,
                        AssetKey = assetKeys[i],
                        VariationNumber = i + 1,
                        // "Which model made this image" provenance + the recipe powering "generate in this style".
                        ModelId = stamp.ModelId,
                        Seed = v.Seed,
                        ComposedPrompt = v.Prompt.Truncate(2000),
                        RecipeJson = v.RecipeJson,
                        PresetKeySnapshot = stamp.PresetKey,
                        Channel = job.Channel,
                        Tier = stamp.Tier,
                        Framing = v.Framing,
                        // SourceRecipeAssetId (reference slice) / IsFavorite (favorite slice): defaults.
                    }
                );
            }
        }
        finally
        {
            foreach (var webp in produced)
                await webp.DisposeAsync();
        }
    }

    /// <summary>Per-job facts stamped identically onto every persisted variation asset.</summary>
    private readonly record struct VariationStamp(string ModelId, string PresetKey, AiImageTier Tier);

    /// <summary>
    /// Marks the job failed and refunds any credits already charged. Uses a fresh scope/DbContext so a
    /// half-applied tracked state from the failed render attempt can't corrupt the failure write.
    /// </summary>
    /// <remarks>
    /// Runs entirely on <see cref="CancellationToken.None"/>, NOT the render token: this is compensation that must
    /// complete even while the host is shutting down. If the refund and the Failed write observed the (by then
    /// cancelled) render token they would abort, stranding the tenant's already-consumed credits with the job stuck
    /// non-terminal — the very case the re-entrancy guard would then keep re-failing on every shutdown-coincident
    /// pickup.
    /// </remarks>
    private async Task FailJobAsync(int jobId, string reason)
    {
        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var freshDb = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var freshCredits = scope.ServiceProvider.GetRequiredService<IAiStudioCreditService>();

            var fresh = await freshDb
                .AiStudioJobs.IgnoreQueryFilters()
                .FirstOrDefaultAsync(j => j.Id == jobId, CancellationToken.None);

            if (fresh is null || fresh.Status is AiStudioJobStatus.Completed or AiStudioJobStatus.Failed)
                return;

            // Refund from the ledger, not fresh.CreditsCharged: the charge may have been consumed and committed
            // while the job's CreditsCharged write never landed (separate SaveChanges). RefundConsumedAsync nets
            // consumption against any prior refund for this job — authoritative and idempotent.
            var refund = await freshCredits.RefundConsumedAsync(
                fresh.TenantId,
                ConsumeRef(fresh.Id),
                RefundRef(fresh.Id),
                CancellationToken.None
            );
            if (refund.IsFailure)
                LogRefundFailed(fresh.Id, fresh.TenantId, fresh.CreditsCharged);

            // Truncate to the column limit (1024) so an oversized exception message can't break the save.
            var failResult = fresh.Fail(reason.Truncate(1024), timeProvider.GetUtcNow());
            if (failResult.IsSuccess)
                await freshDb.SaveChangesAsync(CancellationToken.None);
            else
                // The guard above guarantees a non-terminal status, so Fail() should always succeed here. If the
                // state machine ever changes and it doesn't, surface it: credits are already refunded, so silently
                // skipping the save would strand the job as a non-terminal zombie that never reaches the tenant.
                LogFailTransitionRejected(fresh.Id, fresh.Status.ToString());

            // Best-effort: remove any objects the failed attempt wrote (source + partial variation uploads).
            // Their DB rows were never committed, so nothing else will ever reference or clean them.
            // DeleteJobAssetsAsync swallows its own storage faults internally, so if S3 cleanup fails it never
            // reaches the outer catch — preventing a cleanup-only failure from logging as LogFailHandlingFailed
            // and falsely implying the whole FailJobAsync (refund + DB write) broke.
            await assets.DeleteJobAssetsAsync(fresh.TenantId, fresh.Id, fresh.VariationCount, CancellationToken.None);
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

    [LoggerMessage(
        LogLevel.Error,
        "AiStudioJobRunner: job {JobId} credits refunded but Fail() was rejected in state {Status}; job left non-terminal — investigate the state machine."
    )]
    private partial void LogFailTransitionRejected(int jobId, string status);

    [LoggerMessage(
        LogLevel.Warning,
        "AiStudioJobRunner: job {JobId} (tenant {TenantId}) requested reproduce of asset {SourceAssetId} but its recipe was unavailable; rendering a fresh (non-reproduced) scene."
    )]
    private partial void LogReproduceRecipeUnavailable(int jobId, int tenantId, int sourceAssetId);
}
