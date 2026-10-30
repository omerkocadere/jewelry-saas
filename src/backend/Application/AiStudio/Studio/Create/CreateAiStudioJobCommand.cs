using System.Diagnostics;
using KuyumSmart.Application.AiStudio.Studio.Rendering;
using KuyumSmart.Application.Common.Interfaces.AiStudio;
using KuyumSmart.Domain.AiStudio.Studio;
using KuyumSmart.Domain.AiStudio.Studio.Directions;
using KuyumSmart.Domain.AiStudio.Studio.Events;
using KuyumSmart.Domain.AiStudio.Studio.Inspirations;
using KuyumSmart.Domain.Products;

namespace KuyumSmart.Application.AiStudio.Studio.Create;

/// <summary>
/// Queues an AI Studio render job for the current tenant: checks the credit balance, stores the source image,
/// and persists the job as <see cref="AiStudioJobStatus.Queued"/>. The background processor performs the
/// actual render. Returns the new job id. The plan's module is not checked here — the AiStudio endpoint group's
/// gate (Core) refuses a tenant without it before this command is sent.
/// </summary>
/// <param name="Source">Where the source photo comes from.</param>
/// <param name="Recipe">What the job renders against — a picked scene, or a recipe it reproduces.</param>
/// <param name="Channel">Publish target — drives aspect ratio, quality tier, and per-variation credit cost
/// (<see cref="AiStudioChannels"/>).</param>
/// <param name="UserDirection">Optional free-text creative direction, folded into every variation's prompt.</param>
public sealed record CreateAiStudioJobCommand(
    AiStudioJobSource Source,
    AiStudioJobRecipe Recipe,
    int VariationCount,
    AiStudioChannel Channel,
    string? UserDirection = null
) : ICommand<int>, ITenantScoped;

/// <summary>
/// Where the source photo comes from. Closed: the private constructor means only the two cases below can
/// exist, so "both set" and "neither set" are not states this command can be in. They used to be — two
/// nullable parameters and two validator rules that did nothing but forbid what the type allowed.
/// </summary>
public abstract record AiStudioJobSource
{
    private AiStudioJobSource() { }

    /// <summary>Upload path: untrusted client bytes, still to run the full ingest. A raw <c>Stream</c> and not
    /// an <c>IFormFile</c> because a file nested inside a bound record does not survive client generation as
    /// multipart (same limitation <c>CreateProductCommand.Images</c> hit) — moot here, since this command is
    /// never bound directly; both endpoints construct it manually.</summary>
    public sealed record Upload(Stream Stream) : AiStudioJobSource;

    /// <summary>Product path: an existing <c>ProductImage</c>, copied server-side. Its category gives the job
    /// a reliable jewelry type (<see cref="JewelryTypeResolver.FromCategoryCode"/>); the upload path has no
    /// such signal, so the type stays Unknown until the vision planner backfills it.</summary>
    public sealed record ProductImage(int ProductImageId) : AiStudioJobSource;
}

/// <summary>
/// What the job renders against. Closed, for the same reason as <see cref="AiStudioJobSource"/>: the three
/// cases were three nullable parameters, and picking two of them at once was a real request the wire could
/// send. Now it cannot be built, so the handler has one case to resolve instead of a precedence order.
/// </summary>
public abstract record AiStudioJobRecipe
{
    private AiStudioJobRecipe() { }

    /// <summary>Builds the recipe from the three optional fields the wire carries. JSON has no unions, so the
    /// request shape stays flat and THIS is the one place it becomes a real one — which makes it the one place
    /// a malformed combination has to be rejected instead of silently resolved. Everything downstream, handler
    /// and validator alike, then works with a choice that is already known to be well formed.</summary>
    public static Result<AiStudioJobRecipe> From(string? sceneKey, int? reuseAssetId, int? inspirationId)
    {
        if (reuseAssetId is not null && inspirationId is not null)
            return Result.Failure<AiStudioJobRecipe>(AiStudioErrors.ConflictingRecipeSources);

        if (inspirationId is int id)
            return id > 0 ? new Inspiration(id) : Result.Failure<AiStudioJobRecipe>(AiStudioErrors.InvalidRecipeSource);

        if (reuseAssetId is int assetId)
            return assetId > 0
                ? new ReuseAsset(assetId)
                : Result.Failure<AiStudioJobRecipe>(AiStudioErrors.InvalidRecipeSource);

        return string.IsNullOrWhiteSpace(sceneKey)
            ? Result.Failure<AiStudioJobRecipe>(AiStudioErrors.SceneRequired)
            : new Scene(sceneKey);
    }

    /// <summary>The jeweler picked a scene (spec §4). Required, and that is the whole point: an unpicked tile
    /// used to fall through to the hidden "auto" row, whose sentence names no surface, no light and no palette.
    /// Choosing nothing bought the dullest render the system makes, and no screen said so.</summary>
    public sealed record Scene(string CreativeDirectionKey) : AiStudioJobRecipe;

    /// <summary>Reproduce a library asset's recipe on a new source. The scene comes from that asset.</summary>
    public sealed record ReuseAsset(int AssetId) : AiStudioJobRecipe;

    /// <summary>Reproduce a curated gallery inspiration ("generate one like this"). Its own case and not a
    /// reuse of <see cref="ReuseAsset"/> because an inspiration is platform-owned: resolving it needs no
    /// cross-tenant asset lookup, so the source jeweler's asset is never touched or named.</summary>
    public sealed record Inspiration(int InspirationId) : AiStudioJobRecipe;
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

        var direction = await ResolveDirectionAsync(request.Recipe, cancellationToken);
        if (direction.IsFailure)
            return Result.Failure<int>(direction.Error);

        // Product path: resolve the gallery image up front so a bad id fails before any side effect.
        ProductSource? productSource = null;
        if (request.Source is AiStudioJobSource.ProductImage productImage)
        {
            var resolved = await ResolveProductSourceAsync(productImage.ProductImageId, cancellationToken);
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
            upload = (request.Source, productSource) switch
            {
                (AiStudioJobSource.Upload source, _) => await assets.UploadSourceAsync(
                    tenantId,
                    job.Id,
                    source.Stream,
                    cancellationToken
                ),
                (_, { } product) => await assets.CopySourceAsync(
                    tenantId,
                    job.Id,
                    productImages.SourceObjectKey(product.ImageKey),
                    cancellationToken
                ),
                // ProductImage source always yields a productSource above, or returns early.
                _ => throw new UnreachableException(),
            };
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
        if (request.Recipe is AiStudioJobRecipe.ReuseAsset { AssetId: var styleSourceId })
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
        if (request.Recipe is AiStudioJobRecipe.Inspiration { InspirationId: var inspirationId })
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

    /// <summary>Resolves a product-path source through the tenant + soft-delete filtered Products set (the image
    /// carries the tenant filter, not the soft-delete one: a binned piece's photo is no source); a StockOfficer is
    /// confined to their own store.</summary>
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

    /// <summary>The creative direction (spec §4) the job renders against. One case applies, never two — the
    /// recipe is a closed choice — so there is no precedence to get wrong.</summary>
    private Task<Result<string>> ResolveDirectionAsync(AiStudioJobRecipe recipe, CancellationToken cancellationToken) =>
        recipe switch
        {
            AiStudioJobRecipe.Inspiration i => FromInspirationAsync(i.InspirationId, cancellationToken),
            AiStudioJobRecipe.ReuseAsset a => FromSourceAssetAsync(a.AssetId, cancellationToken),
            AiStudioJobRecipe.Scene s => FromCatalogAsync(s.CreativeDirectionKey, cancellationToken),
            _ => throw new UnreachableException(),
        };

    /// <summary>Gallery reproduce. No filter bypass and no tenant predicate: AiStudioInspiration is
    /// platform-owned (not ITenantEntity), so every tenant legitimately reads the same row. The key is taken as
    /// PROVENANCE and deliberately not re-checked against the active catalog — otherwise deactivating a
    /// direction would retroactively break every inspiration curated under it.</summary>
    private async Task<Result<string>> FromInspirationAsync(int inspirationId, CancellationToken cancellationToken)
    {
        var direction = await dbContext
            .AiStudioInspirations.AsNoTracking()
            .Where(i => i.Id == inspirationId && i.IsActive)
            .Select(i => i.CreativeDirectionKey)
            .SingleOrDefaultAsync(cancellationToken);

        return direction is null
            ? Result.Failure<string>(AiStudioInspirationErrors.NotFound(inspirationId))
            : direction;
    }

    /// <summary>Recipe-reuse. Provenance too, and not re-checked against the catalog for the same reason.</summary>
    private async Task<Result<string>> FromSourceAssetAsync(int assetId, CancellationToken cancellationToken)
    {
        var direction = await dbContext
            .AiStudioAssets.AsNoTracking()
            .Where(a => a.Id == assetId)
            .Select(a => a.CreativeDirectionKey)
            .SingleOrDefaultAsync(cancellationToken);

        return direction is null ? Result.Failure<string>(AiStudioErrors.AssetNotFound(assetId)) : direction;
    }

    /// <summary>A jeweler-picked scene — the only case checked against the live catalog, because it is the only
    /// one that is a choice rather than a record of one. "auto" is exempt from the active check: the seeder
    /// always creates that row inactive, and the runner still degrades to it when a job's scene was removed
    /// after the job was created.</summary>
    private async Task<Result<string>> FromCatalogAsync(string sceneKey, CancellationToken cancellationToken)
    {
        var key = sceneKey.Trim().ToLowerInvariant();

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
            SourceRecipeAssetId = (request.Recipe as AiStudioJobRecipe.ReuseAsset)?.AssetId,
            SourceInspirationId = (request.Recipe as AiStudioJobRecipe.Inspiration)?.InspirationId,
            Status = AiStudioJobStatus.AwaitingSource,
        };
}
