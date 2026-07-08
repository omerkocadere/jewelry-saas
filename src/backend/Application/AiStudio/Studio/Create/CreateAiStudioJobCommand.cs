using KuyumSmart.Application.AiStudio.Studio.Rendering;
using KuyumSmart.Application.Common.Interfaces.AiStudio;
using KuyumSmart.Domain.AiStudio.Studio;
using KuyumSmart.Domain.AiStudio.Studio.Events;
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
/// <c>Stream</c> rather than an <c>IFormFile</c> property because NSwag can't generate a working multipart
/// client for a file nested inside a bound record (same limitation <c>CreateProductCommand.Images</c> hit) —
/// not that it matters here, since this command is never bound directly; both endpoints construct it manually.</param>
/// <param name="Channel">Publish target — drives aspect ratio, quality tier, and per-variation credit cost
/// (<see cref="AiStudioChannels"/>).</param>
/// <param name="JewelryType">Jewelry product family (playbook §5.2). Null/Unknown composes type-neutral.</param>
/// <param name="PinnedRole">Optional pinned composition role; null spreads the channel-ranked roles across the set.</param>
/// <param name="Mode">Explore (default) varies the scene per variation; Consistent holds one scene across the
/// set. Null resolves to the handler default (Explore).</param>
/// <param name="UserDirection">Optional free-text creative direction, folded into every variation's prompt.</param>
/// <param name="SourceRecipeAssetId">Reproduce this library asset's recipe on the new source; when set,
/// <paramref name="SceneFamilyId"/> is ignored.</param>
/// <param name="SourceProductImageId">Product-path source: an existing <c>ProductImage</c> copied server-side.
/// Also auto-fills <paramref name="JewelryType"/> from the product's category when left Unknown.</param>
public sealed record CreateAiStudioJobCommand(
    Stream? Source,
    int VariationCount,
    int SceneFamilyId,
    AiStudioChannel Channel,
    JewelryType? JewelryType = null,
    CompositionRole? PinnedRole = null,
    VariationMode? Mode = null,
    string? UserDirection = null,
    int? SourceRecipeAssetId = null,
    int? SourceProductImageId = null
) : ICommand<int>, ITenantScoped, IRequiresModule
{
    TenantModules IRequiresModule.RequiredModule => TenantModules.AiStudio;
}

internal sealed class CreateAiStudioJobCommandHandler(
    IApplicationDbContext dbContext,
    IAiStudioAssetService assets,
    IAiStudioCreditService credits,
    IAiStudioJobQueue jobQueue,
    IProductImageService productImages,
    ICurrentUser currentUser,
    AiStudioAssetEventNotifier eventNotifier
) : ICommandHandler<CreateAiStudioJobCommand, int>
{
    // Defaults applied when the client omits an optional creative lever (the one-click flow). Named for
    // discoverability (these are product-tuning knobs) and private since the handler is their only consumer.
    // Living here rather than on the command record also avoids the parameter-name-shadows-the-type collision
    // that would otherwise force each enum to be written fully qualified.
    private const JewelryType DefaultJewelryType = JewelryType.Unknown;
    private const VariationMode DefaultMode = VariationMode.Explore;

    public async Task<Result<int>> Handle(CreateAiStudioJobCommand request, CancellationToken cancellationToken)
    {
        var tenantId = currentUser.TenantId!.Value;

        var mode = request.Mode ?? DefaultMode;

        var scene = await ResolveSceneAsync(request, cancellationToken);
        if (scene.IsFailure)
            return Result.Failure<int>(scene.Error);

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
        var job = NewJob(request, tenantId, scene.Value, ResolveJewelryType(request, productSource), mode);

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
        // asset's own denormalized columns (JewelryType/SceneKeySnapshot/Role/Channel/RecipeJson).
        if (request.SourceRecipeAssetId is int styleSourceId)
        {
            var styleSource = await dbContext
                .AiStudioAssets.AsNoTracking()
                .FirstOrDefaultAsync(a => a.Id == styleSourceId, cancellationToken);
            if (styleSource is not null)
                await eventNotifier.NotifyAsync(styleSource, AiStudioAssetEventType.ReproduceSourced);
        }

        return job.Id;
    }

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

    /// <summary>An explicit hint always wins; Unknown on the product path falls back to the category code.</summary>
    private static JewelryType ResolveJewelryType(CreateAiStudioJobCommand request, ProductSource? productSource)
    {
        var jewelryType = request.JewelryType ?? DefaultJewelryType;
        return jewelryType == JewelryType.Unknown && productSource is not null
            ? JewelryTypeResolver.FromCategoryCode(productSource.CategoryCode)
            : jewelryType;
    }

    /// <summary>Recipe-reuse takes the scene id from the source asset's job (works even if the tile was later
    /// deactivated). Otherwise validates the client-picked tile against the catalog.</summary>
    private async Task<Result<int>> ResolveSceneAsync(
        CreateAiStudioJobCommand request,
        CancellationToken cancellationToken
    )
    {
        if (request.SourceRecipeAssetId is int sourceAssetId)
        {
            var sceneId = await dbContext
                .AiStudioAssets.AsNoTracking()
                .Where(a => a.Id == sourceAssetId)
                .Select(a => (int?)a.Job!.SceneFamilyId)
                .SingleOrDefaultAsync(cancellationToken);
            if (sceneId is null)
                return Result.Failure<int>(AiStudioErrors.AssetNotFound(sourceAssetId));
            return sceneId.Value;
        }

        var scene = await dbContext
            .SceneFamilies.AsNoTracking()
            .Where(s => s.Id == request.SceneFamilyId)
            .Select(s => new { s.Id, s.IsActive })
            .SingleOrDefaultAsync(cancellationToken);

        if (scene is null)
            return Result.Failure<int>(AiStudioErrors.SceneNotFound(request.SceneFamilyId));
        if (!scene.IsActive)
            return Result.Failure<int>(AiStudioErrors.SceneInactive);

        return scene.Id;
    }

    private static AiStudioJob NewJob(
        CreateAiStudioJobCommand request,
        int tenantId,
        int sceneFamilyId,
        JewelryType jewelryType,
        VariationMode mode
    ) =>
        new()
        {
            TenantId = tenantId,
            VariationCount = request.VariationCount,
            SceneFamilyId = sceneFamilyId,
            Channel = request.Channel,
            JewelryType = jewelryType,
            PinnedRole = request.PinnedRole,
            Mode = mode,
            UserDirection = string.IsNullOrWhiteSpace(request.UserDirection) ? null : request.UserDirection.Trim(),
            SourceRecipeAssetId = request.SourceRecipeAssetId,
            Status = AiStudioJobStatus.AwaitingSource,
        };
}
