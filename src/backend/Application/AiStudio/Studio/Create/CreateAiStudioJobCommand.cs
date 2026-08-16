using KuyumSmart.Application.AiStudio.Studio.Rendering;
using KuyumSmart.Application.Common.Interfaces.AiStudio;
using KuyumSmart.Domain.AiStudio.Studio;
using KuyumSmart.Domain.AiStudio.Studio.Directions;
using KuyumSmart.Domain.AiStudio.Studio.Events;
using KuyumSmart.Domain.AiStudio.Studio.Inspirations;
using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Subscriptions;

namespace KuyumSmart.Application.AiStudio.Studio.Create;

/// <summary>
/// Queues an AI Studio render job for the current tenant: gates on the AiStudio module + credit balance,
/// stores the source image, and persists the job as <see cref="AiStudioJobStatus.Queued"/>. The background
/// processor performs the actual render. Returns the new job id.
/// </summary>
/// <param name="Source">Upload-path source stream, supplied by the endpoint. Null on the product path. Exactly
/// one of this and <paramref name="SourceProductImageId"/> must be set (validator-enforced). Stays a raw
/// <c>Stream</c> rather than an <c>IFormFile</c> property because a file nested inside a bound record does not
/// survive client generation as multipart (same limitation <c>CreateProductCommand.Images</c> hit) —
/// not that it matters here, since this command is never bound directly; both endpoints construct it manually.</param>
/// <param name="Channel">Publish target — drives aspect ratio, quality tier, and per-variation credit cost
/// (<see cref="AiStudioChannels"/>).</param>
/// <param name="CreativeDirectionKey">The creative direction (spec §4) to render against. Blank/null resolves
/// to the hidden "auto" direction. Ignored when <paramref name="SourceRecipeAssetId"/> is set — recipe-reuse
/// takes the direction from the source asset instead.</param>
/// <param name="UserDirection">Optional free-text creative direction, folded into every variation's prompt.</param>
/// <param name="SourceRecipeAssetId">Reproduce this library asset's recipe on the new source; when set,
/// <paramref name="CreativeDirectionKey"/> is ignored.</param>
/// <param name="SourceProductImageId">Product-path source: an existing <c>ProductImage</c> copied server-side.
/// Its category derives the job's jewelry type (<see cref="JewelryTypeResolver.FromCategoryCode"/>). The upload
/// path has no such signal — the type stays Unknown until the vision planner's detection backfills it.</param>
/// <param name="SourceInspirationId">Reproduce a curated GALLERY inspiration's recipe on the new source
/// ("generate one like this"); when set, <paramref name="CreativeDirectionKey"/> is ignored. Mutually exclusive
/// with <paramref name="SourceRecipeAssetId"/> — both name a recipe source, and the validator rejects a request
/// carrying two. A separate parameter and not a reuse of that one because the inspiration is platform-owned:
/// resolving it needs no cross-tenant asset lookup, so the source jeweler's asset is never touched or named.</param>
public sealed record CreateAiStudioJobCommand(
    Stream? Source,
    int VariationCount,
    AiStudioChannel Channel,
    string? CreativeDirectionKey = null,
    string? UserDirection = null,
    int? SourceRecipeAssetId = null,
    int? SourceProductImageId = null,
    int? SourceInspirationId = null
) : ICommand<int>, ITenantScoped, IRequiresModule
{
    TenantModules IRequiresModule.RequiredModule => TenantModules.AiStudio;
}

internal sealed partial class CreateAiStudioJobCommandHandler(
    IApplicationDbContext dbContext,
    IAiStudioAssetService assets,
    IAiStudioCreditService credits,
    IAiStudioJobQueue jobQueue,
    IProductImageService productImages,
    ICurrentUser currentUser,
    AiStudioAssetEventNotifier eventNotifier,
    ILogger<CreateAiStudioJobCommandHandler> logger
) : ICommandHandler<CreateAiStudioJobCommand, int>
{
    public async Task<Result<int>> Handle(CreateAiStudioJobCommand request, CancellationToken cancellationToken)
    {
        var tenantId = currentUser.TenantId!.Value;

        var direction = await ResolveDirectionAsync(request, cancellationToken);
        if (direction.IsFailure)
            return Result.Failure<int>(direction.Error);

        // Product path: resolve the gallery image up front so a bad id fails before any side effect.
        ProductSource? productSource = null;
        if (request.SourceProductImageId is int productImageId)
        {
            var resolved = await ResolveProductSourceAsync(productImageId, cancellationToken);
            if (resolved.IsFailure)
                return Result.Failure<int>(resolved.Error);
            productSource = resolved.Value;
        }

        var creditCost = request.VariationCount * AiStudioChannels.CreditCost(request.Channel);
        var balanceCheck = await credits.EnsureSufficientBalanceAsync(tenantId, creditCost, cancellationToken);
        if (balanceCheck.IsFailure)
            return Result.Failure<int>(balanceCheck.Error);

        // Persist first (AwaitingSource, not yet processable) to get the job id the source S3 key embeds.
        var job = NewJob(request, tenantId, direction.Value, ResolveJewelryType(productSource));

        Result<string> upload;
        try
        {
            dbContext.AiStudioJobs.Add(job);
            await dbContext.SaveChangesAsync(cancellationToken);

            // Product path: the stored product source already went through the shared validate→normalize→encode
            // ingest (same 2048/Q90 standard) when it was uploaded to the product, so it becomes the job source
            // via a SERVER-SIDE storage copy — no download through the app, no pixel decode, and no second lossy
            // re-encode eating a quality generation. The upload path runs the full ingest on the untrusted
            // client bytes (the validator guarantees Source when no product image id is given).
            upload = productSource is not null
                ? await assets.CopySourceAsync(
                    tenantId,
                    job.Id,
                    productImages.SourceObjectKey(productSource.ImageKey),
                    cancellationToken
                )
                : await assets.UploadSourceAsync(tenantId, job.Id, request.Source!, cancellationToken);
        }
        catch
        {
            // Source couldn't be stored — drop the stub so it can't linger as an inert AwaitingSource orphan.
            await DropStubJobAsync(job);
            throw;
        }

        if (upload.IsFailure)
        {
            await DropStubJobAsync(job);
            return Result.Failure<int>(upload.Error);
        }

        job.SourceImageKey = upload.Value;
        job.MarkQueued();
        await dbContext.SaveChangesAsync(cancellationToken);

        // Enqueue only after commit, so the (possibly remote) worker always finds a persisted, Queued row.
        jobQueue.Enqueue(job.Id);

        // Post-commit analytics: being picked as a style source ("generate in this style") is a like-signal
        // for the SOURCE asset. Loaded fresh (rare path) — no Job include needed, the event reads only the
        // asset's own denormalized columns (JewelryType/CreativeDirectionKey/Channel/RecipeJson).
        if (request.SourceRecipeAssetId is int styleSourceId)
        {
            var styleSource = await dbContext
                .AiStudioAssets.AsNoTracking()
                .FirstOrDefaultAsync(a => a.Id == styleSourceId, cancellationToken);
            if (styleSource is not null)
                await eventNotifier.NotifyAsync(styleSource, AiStudioAssetEventType.ReproduceSourced);
        }

        // Gallery reproduce: bump the inspiration's use counter, which is what "most used first" sorts on.
        //
        // Here and nowhere else. Not on a gallery READ — scrolling past a tile is not usage, and an infinite-
        // scroll grid would inflate every counter on every visit, which is the gaming vector the counter exists
        // to avoid. Not on job COMPLETION in the runner — that needs a second write path and leaves the counter
        // a whole render behind the gallery the jeweler is looking at; "most used" means "most chosen", and the
        // choice happens here. Not inside the job's transaction — a counter failure must never fail a paid job.
        //
        // ExecuteUpdateAsync, not read-modify-write: one atomic UPDATE with no lost updates under concurrency,
        // no change tracker and no audit churn on a counter. Once per JOB, not per variation — picking one
        // inspiration and rendering four variations is one use.
        //
        // No AiStudioAssetEvent is published: a tenant reproducing a curated image is not the SOURCE tenant's
        // vote, and stamping their like-rate with it would corrupt /platform/ai-studio-stats the same way an
        // unguarded curator download would.
        if (request.SourceInspirationId is int inspirationId)
        {
            // Swallowed and logged, because the sentence above is only true if it is: the job is committed and
            // already enqueued by this point, so letting a deadlock victim or a command timeout escape would
            // return 500 for a render that runs and bills anyway — the client never learns the job id and the
            // jeweler cannot see what they paid for. CancellationToken.None for the same reason the event
            // notifier uses it: the action has committed, so a caller cancellation must not drop the fact.
            try
            {
                await dbContext
                    .AiStudioInspirations.Where(i => i.Id == inspirationId)
                    .ExecuteUpdateAsync(
                        s => s.SetProperty(i => i.UseCount, i => i.UseCount + 1),
                        CancellationToken.None
                    );
            }
            catch (Exception ex)
            {
                LogUseCountBumpFailed(logger, ex, inspirationId, job.Id);
            }
        }

        return job.Id;
    }

    [LoggerMessage(
        LogLevel.Warning,
        "Failed to bump UseCount for AI Studio inspiration {InspirationId} after queuing job {JobId}"
    )]
    private static partial void LogUseCountBumpFailed(ILogger logger, Exception ex, int inspirationId, int jobId);

    /// <summary>Drops the inert AwaitingSource stub when the source can't be stored. No-op if the insert never
    /// completed. Uses <see cref="CancellationToken.None"/> since the trigger may itself be a cancellation.</summary>
    private async Task DropStubJobAsync(AiStudioJob job)
    {
        if (job.Id == 0)
            return;

        dbContext.AiStudioJobs.Remove(job);
        await dbContext.SaveChangesAsync(CancellationToken.None);
    }

    private sealed record ProductSource(string ImageKey, string CategoryCode);

    /// <summary>Resolves a product-path source through the tenant + soft-delete filtered Products set
    /// (ProductImage itself carries no TenantId); a StockOfficer is confined to their own store.</summary>
    private async Task<Result<ProductSource>> ResolveProductSourceAsync(
        int productImageId,
        CancellationToken cancellationToken
    )
    {
        var source = await dbContext
            .Products.AsNoTracking()
            .Where(p => p.Images.Any(i => i.Id == productImageId))
            .Select(p => new
            {
                p.StoreId,
                CategoryCode = p.Category!.Code,
                p.Images.First(i => i.Id == productImageId).ImageKey,
            })
            .SingleOrDefaultAsync(cancellationToken);

        if (source is null)
            return Result.Failure<ProductSource>(AiStudioErrors.ProductImageNotFound(productImageId));

        if (currentUser.IsStockOfficer && source.StoreId != currentUser.StoreId)
            return Result.Failure<ProductSource>(ProductErrors.StoreForbidden);

        return new ProductSource(source.ImageKey, source.CategoryCode);
    }

    // Upload path has no category signal → Unknown (the runner fills it from the LLM's vision detection).
    // Product path derives a reliable type from the product's category.
    private static JewelryType ResolveJewelryType(ProductSource? productSource) =>
        productSource is not null
            ? JewelryTypeResolver.FromCategoryCode(productSource.CategoryCode)
            : JewelryType.Unknown;

    /// <summary>
    /// Three paths, in precedence order. <b>Gallery reproduce</b> and <b>recipe-reuse</b> both take the creative
    /// direction key as PROVENANCE — from the inspiration, or from the source asset's job — and neither is
    /// re-checked against the catalog, so both keep working after the direction is deactivated. Only the third
    /// path validates: a client-picked key is checked against the catalog, and blank resolves to the hidden
    /// "auto" direction, itself exempt from the active check by design (the seeder always creates it inactive).
    /// </summary>
    private async Task<Result<string>> ResolveDirectionAsync(
        CreateAiStudioJobCommand request,
        CancellationToken cancellationToken
    )
    {
        // Gallery reproduce. No filter bypass and no tenant predicate: AiStudioInspiration is platform-owned
        // (not ITenantEntity), so every tenant legitimately reads the same row. Like recipe-reuse below, the
        // direction key is taken as PROVENANCE and is deliberately not re-checked against the active catalog —
        // otherwise deactivating a direction would retroactively break every inspiration curated under it.
        if (request.SourceInspirationId is int inspirationId)
        {
            var inspirationDirection = await dbContext
                .AiStudioInspirations.AsNoTracking()
                .Where(i => i.Id == inspirationId && i.IsActive)
                .Select(i => i.CreativeDirectionKey)
                .SingleOrDefaultAsync(cancellationToken);
            if (inspirationDirection is null)
                return Result.Failure<string>(AiStudioInspirationErrors.NotFound(inspirationId));
            return inspirationDirection;
        }

        if (request.SourceRecipeAssetId is int sourceAssetId)
        {
            var directionKey = await dbContext
                .AiStudioAssets.AsNoTracking()
                .Where(a => a.Id == sourceAssetId)
                .Select(a => a.CreativeDirectionKey)
                .SingleOrDefaultAsync(cancellationToken);
            if (directionKey is null)
                return Result.Failure<string>(AiStudioErrors.AssetNotFound(sourceAssetId));
            return directionKey;
        }

        var key = string.IsNullOrWhiteSpace(request.CreativeDirectionKey)
            ? "auto"
            : request.CreativeDirectionKey.Trim().ToLowerInvariant();

        var direction = await dbContext
            .CreativeDirections.AsNoTracking()
            .Where(d => d.Key == key)
            .Select(d => new { d.IsActive })
            .SingleOrDefaultAsync(cancellationToken);

        if (direction is null)
            return Result.Failure<string>(CreativeDirectionErrors.NotFound(key));
        if (key != "auto" && !direction.IsActive)
            return Result.Failure<string>(CreativeDirectionErrors.Inactive);

        return key;
    }

    private static AiStudioJob NewJob(
        CreateAiStudioJobCommand request,
        int tenantId,
        string creativeDirectionKey,
        JewelryType jewelryType
    ) =>
        new()
        {
            TenantId = tenantId,
            VariationCount = request.VariationCount,
            CreativeDirectionKey = creativeDirectionKey,
            Channel = request.Channel,
            JewelryType = jewelryType,
            UserDirection = string.IsNullOrWhiteSpace(request.UserDirection) ? null : request.UserDirection.Trim(),
            SourceRecipeAssetId = request.SourceRecipeAssetId,
            SourceInspirationId = request.SourceInspirationId,
            Status = AiStudioJobStatus.AwaitingSource,
        };
}
