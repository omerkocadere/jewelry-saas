using Hangfire;
using KuyumSmart.Application.AiStudio.Studio.Rendering;
using KuyumSmart.Application.Common.Interfaces.AiStudio;
using KuyumSmart.Application.Common.Interfaces.Tenancy;
using KuyumSmart.Domain.AiStudio.Studio;
using KuyumSmart.Domain.AiStudio.Studio.Events;
using KuyumSmart.Infrastructure.Data;
using KuyumSmart.Infrastructure.Services.AiStudio;
using Microsoft.Extensions.DependencyInjection;

namespace KuyumSmart.Infrastructure.Services.Background;

/// <summary>
/// Drives one queued AI Studio render job to completion: validate → remove background → charge credits →
/// render N variations → persist library assets. Invoked once per Hangfire job enqueue.
/// </summary>
/// <remarks>
/// Hangfire resolves this from a per-job DI scope, and <see cref="RunAsync"/> renders on a second instance resolved
/// from a child scope in the platform data scope, so the <see cref="ApplicationDbContext"/> and providers the render
/// uses are scoped to this execution and carry its data scope; the services Hangfire injects into the first are left
/// unused. <see cref="AutomaticRetryAttribute"/> is set to 0 attempts because
/// credit charging is forward-only; an interrupted job is detected via the re-entrancy guard and failed cleanly
/// with a refund so the tenant can re-create it. Enqueued by this type, never an interface: Hangfire reads its filter
/// attributes off the type it was handed, so on an interface that attribute would never be seen — and a failed render
/// would be retried ten times, charging nothing back the first nine.
/// </remarks>
[AutomaticRetry(Attempts = 0)]
public sealed partial class AiStudioJobRunner(
    ApplicationDbContext dbContext,
    IAiImageProvider provider,
    ISceneComposer composer,
    ICreativeSetPlanner planner,
    IAiStudioAssetService assets,
    IAiStudioCreditService credits,
    IServiceScopeFactory scopeFactory,
    IDataScopeRunner scopes,
    TimeProvider timeProvider,
    AiStudioAssetEventNotifier eventNotifier,
    IOptionsMonitor<AiStudioOptions> aiStudioOptions,
    ILogger<AiStudioJobRunner> logger
)
{
    /// <summary>The tier this render actually runs at. Normally the channel's own; configuration can force one
    /// for every render, which is a Development-only knob for keeping prompt iteration cheap — see
    /// <see cref="ImageQueueOptions.TierOverride"/> for what it costs and why production leaves it null.
    /// <para>Read through <c>CurrentValue</c>, so flipping it in appsettings takes effect on the next render
    /// with no restart — the same live-read behaviour the model id already has.</para></summary>
    private AiImageTier EffectiveTier(AiStudioChannelDefinition channelDef) =>
        aiStudioOptions.CurrentValue.Queue.TierOverride ?? channelDef.Tier;

    // ============================================================
    // Entry point
    // ============================================================

    /// <param name="redelivered">True only when <see cref="AiStudioJobSweeper"/> re-queued this job because
    /// it believed the original delivery was lost. Gates the abandoned-request guard — see its comment.</param>
    public Task RunAsync(int jobId, bool redelivered, CancellationToken cancellationToken) =>
        scopes.InPlatformAsync(services =>
            services.GetRequiredService<AiStudioJobRunner>().RunInScopeAsync(jobId, redelivered, cancellationToken)
        );

    /// <inheritdoc cref="RunAsync" />
    private async Task RunInScopeAsync(int jobId, bool redelivered, CancellationToken cancellationToken)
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

        var now = timeProvider.GetUtcNow();

        // The two deliveries are NOT interchangeable, and the difference decides whether failing a job is safe.
        //
        // A sweeper delivery is manufactured from AGE alone. The sweeper cannot see Hangfire's queue, so it
        // cannot tell a job whose queue entry was lost from one merely waiting behind a saturated worker pool —
        // and worse, a job it swept while Queued can be claimed by a real worker in the gap before this
        // invocation runs. So a sweeper delivery may only act on the two PRE-QUEUE states, the only ones where
        // no Hangfire entry can exist. Anything further along already belongs to a worker: either that worker is
        // still rendering (leave it alone) or it died, and Hangfire's own redelivery brings the job back here
        // with redelivered:false, where the interrupted guard below is the correct answer.
        if (redelivered)
        {
            if (!job.IsPreQueue)
            {
                LogSweptJobAlreadyClaimed(job.Id, job.Status.ToString());
                return;
            }

            // It caught up between the sweep and this pickup — nothing was lost after all.
            if (!job.IsPastBudget(now))
                return;

            // Abandoned request. Rendering it now would be worse than dropping it: the jeweler stopped watching
            // and has almost certainly re-submitted — and paid for — the same request, so this render would bill
            // a second time for one intent and drop images nobody asked for into their library. Nothing was
            // charged on this row, so failing it costs the tenant nothing.
            var (stranded, strandedStep) =
                job.Status is AiStudioJobStatus.AwaitingSource
                    ? (AiStudioErrors.SourceUploadIncomplete, "source-upload")
                    : (AiStudioErrors.RenderNeverStarted, "never-started");

            LogJobNeverStarted(job.Id, job.TenantId, job.Status.ToString(), (now - job.Created).TotalMinutes);
            await FailJobAsync(jobId, stranded, AiStudioRenderException.Describe(stranded, strandedStep));
            return;
        }

        // Re-entrancy guard: on a NORMAL delivery, a non-Queued, non-terminal job means a previous attempt was
        // interrupted mid-flight (worker crash/shutdown) and Hangfire has redelivered it after its invisibility
        // timeout. The forward-only lifecycle can't safely resume partial state, so fail it cleanly and refund
        // any charge. Safe here precisely because it is NOT age-based: Hangfire only redelivers once the previous
        // worker stopped renewing its lock.
        if (job.Status != AiStudioJobStatus.Queued)
        {
            // AwaitingSource is not an interrupted RENDER — nothing was ever rendered. It is a create that died
            // mid-upload, and saying "rendering was interrupted" sends the reader hunting for a render that never
            // began. Same terminal outcome, honest reason.
            var (error, step) =
                job.Status is AiStudioJobStatus.AwaitingSource
                    ? (AiStudioErrors.SourceUploadIncomplete, "source-upload")
                    : (AiStudioErrors.RenderInterrupted, "interrupted");

            LogJobInterrupted(job.Id, job.TenantId, job.Status.ToString());
            await FailJobAsync(jobId, error, AiStudioRenderException.Describe(error, step));
            return;
        }

        try
        {
            switch (job.Kind)
            {
                case AiStudioJobKind.Edit:
                    await RenderEditAsync(job, cancellationToken);
                    break;
                case AiStudioJobKind.Upscale:
                    await RenderUpscaleAsync(job, cancellationToken);
                    break;
                default:
                    await RenderAsync(job, cancellationToken);
                    break;
            }
            LogJobCompleted(job.Id, job.TenantId, job.VariationCount);
        }
        catch (OperationCanceledException)
        {
            // Host is stopping. Propagate so Hangfire re-queues the job; the guard above fails it on next pickup.
            throw;
        }
        catch (DbUpdateConcurrencyException)
        {
            // Lost the claim: a concurrent worker (Hangfire at-least-once redelivery) advanced this job's row
            // first, so our status write was rejected by the rowversion token. Abandon SILENTLY — the winning
            // worker owns the job. Crucially we must NOT fall through to FailJobAsync below, which would refund
            // and fail the row out from under the winner. Losing the claim before the charge means no credits
            // were consumed by this worker; if it lost after the charge, the winner's own lifecycle (or the
            // interrupted-guard on a later pickup) handles the refund via ledger netting.
            LogJobClaimLost(jobId);
        }
        catch (Exception ex)
        {
            // Business/provider failure: record it on the job and refund. Not rethrown — this is a handled
            // domain outcome, not an infrastructure error, so it should not pollute Hangfire's failed-jobs list.
            //
            // AiStudioRenderException carries the Error the pipeline raised, so the row stores that CODE and the
            // jeweler reads a message written for the actual cause. Anything else reaching here is a BUG with no
            // error of its own — it still gets a code, the generic one, because a failed job with no resolvable
            // code would drop the frontend back to showing developer text, which is the whole defect being fixed.
            var error = ex is AiStudioRenderException failure ? failure.Error : AiStudioErrors.RenderUnexpected;
            LogJobFailed(ex, job.Id, job.TenantId, ex.Message);
            await FailJobAsync(jobId, error, ex.Message);
        }
    }

    // ============================================================
    // Render pipelines
    // ============================================================

    /// <summary>The hidden fallback creative direction (spec §4) a job renders against when its
    /// <see cref="AiStudioJob.CreativeDirectionKey"/> is blank, or when the chosen direction no longer exists.</summary>
    private const string AutoDirectionKey = "auto";

    private async Task RenderAsync(AiStudioJob job, CancellationToken cancellationToken)
    {
        // 0. Resolve the creative direction (spec §4) this job renders against. Blank key resolves to the
        //    hidden "auto" row; a key that no longer exists (direction force-removed after job creation)
        //    degrades to "auto" too, rather than hard-failing a job whose choice vanished out of band.
        var directionKey = string.IsNullOrWhiteSpace(job.CreativeDirectionKey)
            ? AutoDirectionKey
            : job.CreativeDirectionKey;
        var direction =
            await dbContext
                .CreativeDirections.AsNoTracking()
                .FirstOrDefaultAsync(d => d.Key == directionKey, cancellationToken)
            ?? await dbContext
                .CreativeDirections.AsNoTracking()
                .FirstOrDefaultAsync(d => d.Key == AutoDirectionKey, cancellationToken);
        if (direction is null)
            throw new AiStudioRenderException(
                AiStudioErrors.DirectionMissing(directionKey, AutoDirectionKey),
                "direction"
            );

        // Channel recipe (shared by every variation): output shape/size, quality tier, credit cost, per-tier
        // model — one source of truth so the charge, the provider request and the recorded asset agree.
        var channelDef = AiStudioChannels.Definition(job.Channel);
        // Asked of the ACTIVE provider rather than a specific vendor's options section, so the runner stays
        // provider-neutral and the stamped model can never disagree with the model that actually renders. Still
        // a live read underneath: a model-id change in appsettings takes effect next render, no restart.
        var tier = EffectiveTier(channelDef);
        var modelId = provider.EditModelFor(tier);

        var reproduceSource = await LoadReproduceSourceAsync(job, cancellationToken);
        var reproduce = reproduceSource?.Recipe;

        // The reference render travels as a SECOND image input beside the product photo: the recipe's prose fixes
        // the scene's vocabulary, the picture fixes its reading. Presigned exactly like the source (15-min TTL,
        // the vendor fetches it, no bytes cross this server), and well inside both vendors' image-array caps
        // (kie 14, fal 10). A recipe that carries no reference key at all — an older one, or a reproduce from a
        // source that never had one — renders from prose alone, and the composer is told which case it is so the
        // prompt never points at an image the request does not carry.
        //
        // NOTE: this presigns without checking the object is still there, so a key whose object was deleted
        // fails the render rather than degrading. Making that degrade would cost an S3 HEAD on every reproduce.
        var referenceUrl = reproduceSource?.ReferenceAssetKey is { Length: > 0 } referenceKey
            ? assets.GetExternalDownloadUrl(referenceKey)
            : null;

        // Defensive keyless-job guard, moved ahead of composing: the creative-set planner needs a real image URL
        // (vision), so the presign below must happen before the plan/brief are built, not during Validating.
        if (string.IsNullOrEmpty(job.SourceImageKey))
            throw new AiStudioRenderException(AiStudioErrors.SourceImageMissing, "source-download");

        // Presigned S3 URL (15 min TTL): fal.ai fetches the source directly — the server never downloads it. The
        // creative-set planner (vision) sees this same URL for a product-appropriate plan.
        var sourceUrl = assets.GetExternalDownloadUrl(job.SourceImageKey);

        // Plan N genuinely-different creative scenes for this job (the creative layer only — identity, viewpoint and
        // final-prompt assembly stay deterministic in the composer below). A planning failure FAILS the render
        // (AiStudio:Planner:ThrowOnFailure, on by default) rather than degrading to deterministic plans: the
        // jeweler pays for and publishes whatever comes out, so a quietly weaker image is the worse outcome.
        var directionBrief = DirectionBrief.From(direction);
        var setRequest = new CreativeSetRequest(
            sourceUrl,
            directionBrief,
            job.VariationCount,
            job.UserDirection,
            job.Channel
        );
        // The planner runs on EVERY render, reproduce included. On a reproduce its PLANS are thrown away — the
        // recipe pins those — but the same call also carries the vision DETECTION, and that half is not optional.
        // Jewelry type and metal colour describe the NEW product, which nothing else on this path can see: the
        // recipe belongs to a different piece, and copying its type onto this one would be worse than Unknown
        // (a bracelet's "preserve the clasp and links" aimed at a ring).
        //
        // This deliberately gives up the saving the old shape took — one LLM call and 1-3s per reproduce — and
        // it was the wrong trade at the wrong layer: skipping detection left MetalColourLock empty, so three
        // reproductions of one two-tone ring came back in three different metal colours. A fresh render already
        // sends the same image to the same sub-processor, so this widens cost and latency, not disclosure.
        // A planner failure now fails a reproduce too, exactly as it already fails a fresh render (and refunds).
        var result = await planner.PlanSetAsync(setRequest, cancellationToken);

        // Category-first: a product-path type (or one carried from the source) already resolved wins; vision only
        // fills an Unknown. Backfilling the tracked job persists it before PersistVariationsAsync snapshots the
        // asset, so stats (grouped by JewelryType) keep working.
        if (job.JewelryType == JewelryType.Unknown && result.JewelryType != JewelryType.Unknown)
            job.JewelryType = result.JewelryType;

        // Always the freshly detected colour, never a stored one: it describes THIS product, and on a reproduce
        // the recipe's product is a different piece entirely.
        var metalColour = result.MetalColour;

        // Compose N genuinely-different variation prompts. JobId seeds the recipe draws (playbook §5.6) — two
        // jobs on the same direction draw different combinations.
        var brief = new CreativeBrief(
            job.Id,
            directionBrief,
            job.Channel,
            job.VariationCount,
            job.JewelryType,
            metalColour,
            job.UserDirection,
            result.Plans,
            reproduce,
            HasSceneReference: referenceUrl is not null
        );
        var composed = composer.Compose(brief);

        var specs = composed
            .Select(v => new RenderSpec(
                v.Prompt,
                v.Seed,
                modelId,
                channelDef.Width,
                channelDef.Height,
                tier,
                v.SystemPrompt
            ))
            .ToList();

        // 1. Validating — the source-key presence was already checked above, so this transition never charges
        //    credits for a keyless job.
        EnsureSuccess(job.StartValidating());
        await dbContext.SaveChangesAsync(cancellationToken);

        // 2. RemovingBackground.
        EnsureSuccess(job.StartBackgroundRemoval());
        await dbContext.SaveChangesAsync(cancellationToken);

        // The provider decides HOW the source travels: a URL straight through on the default direct-edit path
        // (no bytes cross this server at all), or in-memory PNG bytes when the cutout actually runs.
        var prepared = await provider.PrepareSourceAsync(sourceUrl, cancellationToken);
        EnsureSuccess(prepared); // DeveloperMessage already names the step; no redundant prefix needed.
        await using var preparedSource = prepared.Value;

        // 3. Charge credits (variationCount × per-channel cost), then enter Rendering.
        await ChargeAndStartRenderingAsync(job, job.VariationCount * channelDef.CreditCost, cancellationToken);

        // 4. Render the variations concurrently — PARTIAL SUCCESS: winners are delivered, only losers are
        //    refunded, so one bad variation doesn't throw away three good images fal already billed us for.
        //    The job fails whole only when every variation failed (classic path, full refund via ledger netting).
        //    The prepared source already carries the right shape for this provider — see PrepareSourceAsync.
        //    The set reference rides SECOND — the prompt says "the first image"/"the second image" and order is
        //    the only thing binding those words to inputs — and always as a URL: it is a stored object, so
        //    PrepareSourceAsync's cutout branch would be actively wrong for it, and a Url input disposes to
        //    nothing. The array is shared by every spec, so a reproduce carries the reference on all its
        //    variations, which is what pinning one look across a set means.
        ProviderImageInput[] imageInputs = referenceUrl is null
            ? [preparedSource]
            : [preparedSource, new ProviderImageInput.Url(referenceUrl)];

        var renders = await provider.GenerateVariationsAsync(imageInputs, specs, cancellationToken);
        ThrowIfAllFailed(renders, $"all {renders.Count} variation(s) failed");

        await PersistVariationsAsync(
            job,
            renders,
            composed,
            new VariationStamp(modelId, direction.Key, tier),
            cancellationToken
        );

        // Refund the failed variations BEFORE the completing SaveChanges: if the process dies right after this
        // refund, the job stays non-terminal, so the re-entrancy guard fails it and FailJobAsync's ledger-netting
        // refund returns exactly the remainder — the two refund paths compose, never stack. A refund
        // Result-failure is logged for manual reconciliation but doesn't fail the job: the delivered assets are
        // real and already paid for.
        var failedCount = renders.Count(r => r.IsFailure);
        if (failedCount > 0)
        {
            var refundAmount = failedCount * channelDef.CreditCost;
            var refund = await credits.RefundConsumedAsync(
                job.TenantId,
                ConsumeRef(job.Id),
                RefundRef(job.Id),
                refundAmount,
                cancellationToken
            );
            if (refund.IsFailure)
                LogPartialRefundFailed(job.Id, job.TenantId, refundAmount);

            // The business metric for "how often does partial failure happen" — channel + distinct error codes
            // ride along so it can be sliced without joining per-variation provider logs.
            var failedCodes = string.Join(", ", renders.Where(r => r.IsFailure).Select(r => r.Error.Code).Distinct());
            LogPartialSuccess(
                job.Id,
                job.TenantId,
                renders.Count - failedCount,
                renders.Count,
                job.Channel.ToString(),
                failedCodes
            );
        }

        // 5. Completed.
        await CompleteJobAsync(job, cancellationToken);
    }

    /// <summary>
    /// Iterate-edit pipeline ("Düzenle", playbook §5.7): one instructed change applied to a finished render.
    /// Shorter than the render path by design — no creative direction, no reproduce recipe, and no background removal
    /// (the input is already a finished image; extracting the product would destroy the scene the edit must
    /// keep). Source bytes come from the edited asset's stored object directly; the prompt comes from
    /// <see cref="ISceneComposer.ComposeEdit"/>; cost is one variation on the inherited channel. Charge,
    /// partial-refund machinery, persist and complete reuse the render path's building blocks unchanged.
    /// </summary>
    private async Task RenderEditAsync(AiStudioJob job, CancellationToken cancellationToken)
    {
        // Channel recipe + per-tier model, same as the render path (Channel was inherited from the source asset
        // at creation, so the edit keeps its aspect/tier/cost).
        var channelDef = AiStudioChannels.Definition(job.Channel);
        var tier = EffectiveTier(channelDef);
        var modelId = provider.EditModelFor(tier);

        // Source asset's audit fields pass through onto the edited variation: same recipe (the look is
        // unchanged), same creative direction.
        var source = await LoadSourceAssetAsync(job, "edit-source", cancellationToken);

        // Compose the edit prompt BEFORE any charge — a compose fault must never cost credits. EditInstruction
        // is validator-guaranteed non-blank at job creation (see CreateAiStudioEditJobCommand); reaching here
        // blank means creation was interrupted before that check landed.
        if (string.IsNullOrWhiteSpace(job.EditInstruction))
            throw new AiStudioRenderException(AiStudioErrors.EditInstructionMissing, "edit-compose");
        var instruction = JewelryIdentityRules.NormalizeDirection(job.EditInstruction);
        var composed = composer.ComposeEdit(new EditBrief(job.Id, job.JewelryType, instruction, source.RecipeJson));
        var specs = new[]
        {
            new RenderSpec(
                composed.Prompt,
                composed.Seed,
                modelId,
                channelDef.Width,
                channelDef.Height,
                tier,
                composed.SystemPrompt
            ),
        };

        // 1+2. Validating (presign the edited asset) + skip background removal. 3. Charge one variation, enter
        //      Rendering.
        var sourceUrl = await BeginDerivedPipelineAsync(job, "edit-source", cancellationToken);
        await ChargeAndStartRenderingAsync(job, channelDef.CreditCost, cancellationToken);

        // 4. Render the single edited variation. One spec ⇒ partial success degenerates to all-or-nothing: a
        //    failure throws and FailJobAsync refunds the full charge. The stored WebP travels by URL; a model
        //    that rejects WebP input (MAI-Image) gets it PNG-normalised by the provider, so the runner stays
        //    model-agnostic (see IImageModelProfile.AcceptsWebpInput).
        var renders = await provider.GenerateVariationsAsync(
            [new ProviderImageInput.Url(sourceUrl)],
            specs,
            cancellationToken
        );
        ThrowIfAllFailed(renders, "the edit variation failed");

        await PersistVariationsAsync(
            job,
            renders,
            [composed],
            new VariationStamp(modelId, source.CreativeDirectionKey, tier),
            cancellationToken
        );

        // 5. Completed.
        await CompleteJobAsync(job, cancellationToken);
    }

    /// <summary>
    /// Print/4K pipeline ("4K Baskı", playbook §6): one finished library asset pixel-upscaled to a print-grade
    /// master. The shortest pipeline — no scene, no composer prompt, no background removal: the content must
    /// come out exactly as it went in, only bigger ("beğenirse upscale", never regenerate). Source bytes come
    /// from the source asset's stored object directly; cost is the flat <see cref="AiStudioChannels.UpscaleCreditCost"/>.
    /// Charge, refund-on-failure, persist and complete reuse the render path's building blocks unchanged.
    /// </summary>
    private async Task RenderUpscaleAsync(AiStudioJob job, CancellationToken cancellationToken)
    {
        // Channel recipe only for the audit stamps (tier) — the upscaler itself is shape-agnostic.
        var channelDef = AiStudioChannels.Definition(job.Channel);
        var modelId = provider.UpscaleModelId;

        // Source asset's audit fields pass through onto the 4K master: same recipe (the look is identical by
        // definition), same creative direction.
        var source = await LoadSourceAssetAsync(job, "upscale-source", cancellationToken);

        // Provenance for the persisted master. No prompt and Seed = 0 — a pixel upscale composes nothing and no
        // seed is sent to the upscaler; 0 honestly marks a non-generative row rather than fabricating one.
        var composed = new RenderVariation(string.Empty, string.Empty, 0, source.RecipeJson);

        // 1+2. Validating (presign the source; the provider only probes its header, fal downloads the full
        //      bytes) + skip background removal. 3. Charge the flat upscale cost, enter Rendering.
        var sourceUrl = await BeginDerivedPipelineAsync(job, "upscale-source", cancellationToken);
        await ChargeAndStartRenderingAsync(job, AiStudioChannels.UpscaleCreditCost, cancellationToken);

        // 4. Upscale — a single provider round-trip; a failure throws and FailJobAsync refunds the charge.
        var upscaled = await provider.UpscaleAsync(sourceUrl, cancellationToken);
        EnsureSuccess(upscaled); // DeveloperMessage already names the step; no redundant prefix needed.

        await PersistVariationsAsync(
            job,
            [upscaled],
            [composed],
            // The channel's own tier, NOT EffectiveTier: an upscale never calls EditModelFor, so the render-tier
            // override cannot reach it, and Topaz produces a 4K master whatever the source was. Stamping this row
            // Social because a dev override happened to be on would record a quality this asset does not have.
            new VariationStamp(modelId, source.CreativeDirectionKey, channelDef.Tier),
            cancellationToken
        );

        // 5. Completed.
        await CompleteJobAsync(job, cancellationToken);
    }

    // ============================================================
    // Pipeline helpers
    // ============================================================

    /// <summary>
    /// Recipe-reuse ("generate in the style of this image"): when the job reproduces a previous render, load
    /// that asset's recipe so the composer pins its direction, plan and look onto the new product. Bypasses the tenant
    /// filter (no tenant context on the background thread) but re-scopes by <c>TenantId</c> as defence-in-depth,
    /// so a stale/forged <c>SourceRecipeAssetId</c> can never read another tenant's recipe. Missing/garbage
    /// recipe degrades gracefully to a normal, freshly-sampled render.
    /// <para>Also serves the curated gallery ("generate one like this"), which reads the platform-owned
    /// inspiration row instead — no tenant re-scoping there, because the gallery is shared by design, and
    /// crucially no fallback to the source asset: the inspiration carries its OWN copy of the recipe, whose
    /// user direction the curator reviewed. Reading the source asset's recipe would replay the original
    /// jeweler's free text (brand, store name) into this tenant's prompt.</para>
    /// </summary>
    private async Task<ReproduceSource?> LoadReproduceSourceAsync(AiStudioJob job, CancellationToken cancellationToken)
    {
        if (job.SourceInspirationId is int inspirationId)
        {
            // IgnoreQueryFilters here lifts SOFT DELETE, deliberately — the inspiration is platform-owned, so
            // there is no tenant filter to lift. The job was created while the inspiration was live; if a curator
            // de-lists or deletes it mid-render, the tenant has already paid for that look and must still get it.
            // Falling back to a generic render on a paid job is the quality miss the north-star rules out.
            var inspiration = await dbContext
                .AiStudioInspirations.IgnoreQueryFilters()
                .AsNoTracking()
                .Where(i => i.Id == inspirationId)
                .Select(i => new { i.RecipeJson, i.AssetKey })
                .SingleOrDefaultAsync(cancellationToken);

            var inspirationRecipe = RenderRecipe.FromJson(inspiration?.RecipeJson);
            if (inspirationRecipe is null)
                LogReproduceRecipeUnavailable(job.Id, job.TenantId, inspirationId);
            return inspirationRecipe is null ? null : new ReproduceSource(inspirationRecipe, inspiration!.AssetKey);
        }

        if (job.SourceRecipeAssetId is not int sourceAssetId)
            return null;

        var source = await dbContext
            .AiStudioAssets.IgnoreQueryFilters()
            .AsNoTracking()
            .Where(a => a.Id == sourceAssetId && a.TenantId == job.TenantId)
            .Select(a => new { a.RecipeJson, a.AssetKey })
            .SingleOrDefaultAsync(cancellationToken);

        var recipe = RenderRecipe.FromJson(source?.RecipeJson);
        // Reproduce was explicitly requested but the recipe is gone or unreadable (asset deleted between create
        // and render, or garbage RecipeJson). Degrade to a fresh sample so the render still succeeds, but log it
        // — the tenant paid expecting the source's look, so a silent generic render is a quality miss (north-star).
        if (recipe is null)
            LogReproduceRecipeUnavailable(job.Id, job.TenantId, sourceAssetId);
        return recipe is null ? null : new ReproduceSource(recipe, source!.AssetKey);
    }

    /// <summary>What "generate in this style" inherits: the recipe that pins the look, AND the stored key of the
    /// reference render itself so it can ride along as a second image input. Both, because they fix different
    /// halves of the same failure — the recipe's six free-text axes fix the scene's vocabulary but not its
    /// reading ("small black velvet pad" came back as a background prop, as a cushion under the piece, and not at
    /// all, from one byte-identical prompt), and the photograph fixes the reading without being expressible in
    /// words. Gemini exposes no API field for an image's role, so the prompt does that labelling — see
    /// <c>CreativeBrief.HasSceneReference</c>.</summary>
    private sealed record ReproduceSource(RenderRecipe Recipe, string? ReferenceAssetKey);

    /// <summary>The source asset's audit fields a derived pipeline (edit, upscale) passes through onto its
    /// result: recipe, creative direction key. Same tenant re-scoping as <see cref="LoadReproduceSourceAsync"/>.
    /// Throws when the asset vanished between create and render — no credits charged yet, so nothing to refund.</summary>
    private async Task<SourceAssetAudit> LoadSourceAssetAsync(
        AiStudioJob job,
        string step,
        CancellationToken cancellationToken
    )
    {
        var source = await dbContext
            .AiStudioAssets.IgnoreQueryFilters()
            .AsNoTracking()
            .Where(a => a.Id == job.SourceAssetId && a.TenantId == job.TenantId)
            .Select(a => new SourceAssetAudit(a.RecipeJson, a.CreativeDirectionKey))
            .SingleOrDefaultAsync(cancellationToken);
        if (source is null)
            throw new AiStudioRenderException(AiStudioErrors.AssetNotFound(job.SourceAssetId ?? 0), step);

        return source;
    }

    /// <summary>Audit pass-through from a derived job's source asset onto its result (see <see cref="LoadSourceAssetAsync"/>).</summary>
    private sealed record SourceAssetAudit(string RecipeJson, string CreativeDirectionKey);

    /// <summary>Derived pipelines' (edit, upscale) shared prologue — steps 1+2: Validating presigns the source
    /// asset's stored object (fal fetches it directly), then background removal is skipped as an in-memory
    /// pass-through (state machine stays forward-only, but no BiRefNet call and no misleading "removing
    /// background" status reaches the client). No credits charged yet, so a fault needs no compensation. Returns
    /// the presigned source URL.</summary>
    private async Task<string> BeginDerivedPipelineAsync(
        AiStudioJob job,
        string step,
        CancellationToken cancellationToken
    )
    {
        EnsureSuccess(job.StartValidating());
        await dbContext.SaveChangesAsync(cancellationToken);

        if (string.IsNullOrEmpty(job.SourceImageKey))
            throw new AiStudioRenderException(AiStudioErrors.SourceImageMissing, step);
        var sourceUrl = assets.GetExternalDownloadUrl(job.SourceImageKey);

        EnsureSuccess(job.StartBackgroundRemoval());
        return sourceUrl;
    }

    /// <summary>Step 3 of every pipeline, the credit-ordering contract in ONE place: consume first, then record
    /// the charge on the job (<c>StartRendering</c>) so a refund is possible if rendering later fails (via
    /// <see cref="FailJobAsync"/>). The wallet runs on its own isolated DbContext, so charging never touches our
    /// change tracker — <paramref name="job"/> stays attached through to Complete.</summary>
    private async Task ChargeAndStartRenderingAsync(
        AiStudioJob job,
        decimal totalCredits,
        CancellationToken cancellationToken
    )
    {
        var consume = await credits.ConsumeAsync(job.TenantId, totalCredits, ConsumeRef(job.Id), cancellationToken);
        EnsureSuccess(consume, "credit-charge");

        EnsureSuccess(job.StartRendering(totalCredits));
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    /// <summary>The partial-success failure policy in ONE place: the job fails only when EVERY variation
    /// failed — a single survivor is enough to deliver. The first error wins the message; sibling failures are
    /// the same class of fault in practice.</summary>
    private static void ThrowIfAllFailed(IReadOnlyList<Result<Stream>> renders, string what)
    {
        if (!renders.All(r => r.IsFailure))
            return;

        // The first error wins: sibling failures are the same class of fault in practice, and the jeweler's
        // message is resolved from its CODE, so "all 4 failed" belongs in the developer text, not in the code.
        throw new AiStudioRenderException(renders[0].Error, "render", what);
    }

    /// <summary>The terminal step every pipeline shares: transition to Completed and persist.</summary>
    private async Task CompleteJobAsync(AiStudioJob job, CancellationToken cancellationToken)
    {
        // What the vendor billed for this job, read once the work is done. The provider is scoped and Hangfire
        // gives each job its own scope, so this instance's running total is exactly this job's cost.
        job.VendorCredits = provider.VendorCreditsUsed;

        EnsureSuccess(job.Complete(timeProvider.GetUtcNow()));
        await dbContext.SaveChangesAsync(cancellationToken);

        // Post-commit analytics: one Produced fact per newly persisted variation — the like-rate denominator.
        // The tracked rows are on job.Assets via EF navigation fixup (same context, matching JobId). Batched
        // into one publish (RecordAiStudioAssetEvent writes all rows in a single SaveChanges) rather than one
        // round-trip per variation. Best-effort by contract: the notifier swallows failures, a lost fact never
        // fails a delivered job.
        await eventNotifier.NotifyManyAsync(job.Assets, AiStudioAssetEventType.Produced);
    }

    // ============================================================
    // Persistence
    // ============================================================

    /// <summary>
    /// Persists the SUCCESSFUL variations: uploads to S3 CONCURRENTLY (independent PUTs of small WebP buffers),
    /// then records each library-asset row SEQUENTIALLY (EF's ChangeTracker isn't thread-safe), pairing outcome
    /// <c>i</c> with composed plan entry <c>i</c> for provenance. A failed variation keeps its slot: survivors
    /// keep their original ordinal (index + 1), so S3 keys, DB rows and filenames stay aligned with the composed
    /// plan even when earlier slots failed. The runner owns every produced stream, so a single finally disposes
    /// them all exactly once, success or failure alike.
    /// </summary>
    private async Task PersistVariationsAsync(
        AiStudioJob job,
        IReadOnlyList<Result<Stream>> renders,
        IReadOnlyList<RenderVariation> composed,
        VariationStamp stamp,
        CancellationToken cancellationToken
    )
    {
        try
        {
            // Contract guard: the provider returns exactly one outcome per spec, in order, and composed is 1:1
            // with the specs — thrown inside the try so the finally still disposes, turning any future provider
            // drift into a clean, refunded failure rather than an IndexOutOfRange after credits are charged.
            if (renders.Count != composed.Count)
                throw new AiStudioRenderException(
                    AiStudioErrors.ProviderOutcomeMismatch(renders.Count, composed.Count),
                    "render"
                );

            // Phase 1 — upload successful variations to S3 concurrently: N uploads finish in roughly one
            // upload's wall-time instead of the sum. Variations are numbered 1..N for the user (index + 1),
            // read verbatim by every downstream consumer (S3 key, DB row, filename, frontend). A failed upload
            // throws here (after WhenAll lets siblings finish) → the job fails and FailJobAsync cleans up.
            var uploaded = await Task.WhenAll(
                Enumerable
                    .Range(0, renders.Count)
                    .Where(i => renders[i].IsSuccess)
                    .Select(async i =>
                    {
                        var upload = await assets.UploadVariationAsync(
                            job.TenantId,
                            job.Id,
                            i + 1,
                            renders[i].Value,
                            cancellationToken
                        );
                        EnsureSuccess(upload, $"upload-variation[{i + 1}]");
                        return (Index: i, AssetKey: upload.Value);
                    })
            );

            // Phase 2 — record the library rows sequentially: instant in-memory Adds (SaveChanges happens later).
            foreach (var (i, assetKey) in uploaded)
            {
                var v = composed[i];
                dbContext.AiStudioAssets.Add(
                    new AiStudioAsset
                    {
                        TenantId = job.TenantId,
                        JobId = job.Id,
                        AssetKey = assetKey,
                        VariationNumber = i + 1,
                        // "Which model made this image" provenance + the recipe powering "generate in this style".
                        ModelId = stamp.ModelId,
                        Seed = v.Seed,
                        ComposedPrompt = v.Prompt.Truncate(2000),
                        SystemPrompt = v.SystemPrompt.Truncate(2000),
                        RecipeJson = v.RecipeJson,
                        CreativeDirectionKey = stamp.DirectionKey,
                        Channel = job.Channel,
                        JewelryType = job.JewelryType,
                        Tier = stamp.Tier,
                        // SourceRecipeAssetId (reference slice) / IsFavorite (favorite slice): defaults.
                    }
                );
            }
        }
        finally
        {
            foreach (var render in renders.Where(r => r.IsSuccess))
                await render.Value.DisposeAsync();
        }
    }

    /// <summary>Per-job facts stamped identically onto every persisted variation asset.</summary>
    private readonly record struct VariationStamp(string ModelId, string DirectionKey, AiImageTier Tier);

    // ============================================================
    // Failure handling
    // ============================================================

    /// <summary>
    /// Marks the job failed and refunds any credits already charged. Uses a fresh scope/DbContext so a
    /// half-applied tracked state from the failed render attempt can't corrupt the failure write.
    /// </summary>
    /// <remarks>
    /// Runs entirely on <see cref="CancellationToken.None"/>, NOT the render token: this is compensation that
    /// must complete even while the host is shutting down. If the refund and the Failed write observed the
    /// (by then cancelled) render token they would abort, stranding the tenant's already-consumed credits with
    /// the job stuck non-terminal — the case the re-entrancy guard would then keep re-failing on every
    /// shutdown-coincident pickup.
    /// </remarks>
    private async Task FailJobAsync(int jobId, Error error, string reason)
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
                cancellationToken: CancellationToken.None
            );
            if (refund.IsFailure)
                LogRefundFailed(fresh.Id, fresh.TenantId, fresh.CreditsCharged);

            // A failed job is not a free job: the vendor may have billed for variations that succeeded before a
            // later step failed, or for a request that completed with no image. The tenant is refunded above;
            // what WE spent still happened and is recorded, or the cost side quietly under-reports every
            // partial failure.
            fresh.VendorCredits = provider.VendorCreditsUsed;

            // Truncate to the column limit (1024) so an oversized exception message can't break the save. The
            // CODE is never truncated — it is a fixed-length constant and the key the jeweler's message resolves
            // from, so a clipped one would silently degrade every reader to the generic fallback text.
            var failResult = fresh.Fail(error.Code, reason.Truncate(1024), timeProvider.GetUtcNow());
            if (failResult.IsSuccess)
                await freshDb.SaveChangesAsync(CancellationToken.None);
            else
                // The guard above guarantees a non-terminal status, so Fail() should always succeed here. If the
                // state machine ever changes and it doesn't: credits are already refunded, so silently skipping
                // the save would strand the job as a non-terminal zombie that never reaches the tenant.
                LogFailTransitionRejected(fresh.Id, fresh.Status.ToString());

            // Best-effort: remove any objects the failed attempt wrote (source + partial variation uploads).
            // Their DB rows were never committed, so nothing else will ever reference or clean them.
            // DeleteJobAssetsAsync swallows its own storage faults, so a cleanup-only failure never reaches the
            // outer catch — it would otherwise falsely log as the refund/DB write having broken.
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
            throw new AiStudioRenderException(result.Error, step ?? "job");
    }

    // ============================================================
    // Ledger references
    // ============================================================

    // Kept in one place so the consume entry and its matching refund entry always agree —
    // RefundConsumedAsync nets one against the other.
    private static string ConsumeRef(int jobId) => $"ai-studio-job:{jobId}";

    private static string RefundRef(int jobId) => $"ai-studio-job-refund:{jobId}";

    // ============================================================
    // Logging
    // ============================================================

    [LoggerMessage(LogLevel.Warning, "AiStudioJobRunner: job {JobId} not found; nothing to render.")]
    private partial void LogJobMissing(int jobId);

    [LoggerMessage(
        LogLevel.Warning,
        "AiStudioJobRunner: job {JobId} (tenant {TenantId}) re-delivered while in {Status}; failing as interrupted."
    )]
    private partial void LogJobInterrupted(int jobId, int tenantId, string status);

    [LoggerMessage(
        LogLevel.Warning,
        "AiStudioJobRunner: job {JobId} (tenant {TenantId}) was still {Status} {AgeMinutes:F1} minutes after creation, so it never reached a worker; failing instead of rendering (nothing charged)."
    )]
    private partial void LogJobNeverStarted(int jobId, int tenantId, string status, double ageMinutes);

    [LoggerMessage(
        LogLevel.Information,
        "AiStudioJobRunner: completed job {JobId} (tenant {TenantId}, {VariationCount} variation(s))."
    )]
    private partial void LogJobCompleted(int jobId, int tenantId, int variationCount);

    /// <summary>Error, not Warning: this is the one outcome where a jeweler pressed Generate, waited, and got
    /// nothing back — credits moved out and back, and no image exists. It reads as a failure to them, so it is
    /// logged as one. The reason is repeated in the MESSAGE rather than left to the attached exception, because
    /// the two are read differently: a log search on "failed; marking Failed" used to return a line that named
    /// only the job, sending the reader to the stack trace to learn whether it was a bad prompt or an empty
    /// vendor account.</summary>
    [LoggerMessage(
        LogLevel.Error,
        "AiStudioJobRunner: job {JobId} (tenant {TenantId}) failed; marking Failed — {Reason}"
    )]
    private partial void LogJobFailed(Exception exception, int jobId, int tenantId, string reason);

    /// <summary>Information, not Warning: the sweeper re-delivering a job a worker has since claimed is the
    /// EXPECTED outcome under load, not a fault. It is logged at all only so a flood of these points at a
    /// saturated worker pool — the condition that makes the sweeper fire on healthy jobs in the first place.</summary>
    [LoggerMessage(
        LogLevel.Information,
        "AiStudioJobRunner: swept job {JobId} was already claimed (now {Status}); leaving it to the worker that owns it."
    )]
    private partial void LogSweptJobAlreadyClaimed(int jobId, string status);

    [LoggerMessage(
        LogLevel.Information,
        "AiStudioJobRunner: job {JobId} claim lost to a concurrent worker (rowversion conflict); abandoning silently."
    )]
    private partial void LogJobClaimLost(int jobId);

    [LoggerMessage(
        LogLevel.Error,
        "AiStudioJobRunner: refund of {Credits} credit(s) for failed job {JobId} (tenant {TenantId}) failed; manual reconciliation needed."
    )]
    private partial void LogRefundFailed(int jobId, int tenantId, decimal credits);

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

    [LoggerMessage(
        LogLevel.Warning,
        "AiStudioJobRunner: job {JobId} (tenant {TenantId}) completed PARTIALLY — {Succeeded}/{Total} variation(s) delivered on {Channel}; failed with [{FailedCodes}]; the failed ones were refunded per-variation."
    )]
    private partial void LogPartialSuccess(
        int jobId,
        int tenantId,
        int succeeded,
        int total,
        string channel,
        string failedCodes
    );

    [LoggerMessage(
        LogLevel.Error,
        "AiStudioJobRunner: per-variation refund of {Credits} credit(s) for partially-failed job {JobId} (tenant {TenantId}) failed; manual reconciliation needed."
    )]
    private partial void LogPartialRefundFailed(int jobId, int tenantId, decimal credits);
}
