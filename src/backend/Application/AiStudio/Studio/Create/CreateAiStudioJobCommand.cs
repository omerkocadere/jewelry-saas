using KuyumSmart.Application.AiStudio.Studio.Rendering;
using KuyumSmart.Application.Common.Interfaces.AiStudio;
using KuyumSmart.Domain.AiStudio.Studio;
using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Subscriptions;

namespace KuyumSmart.Application.AiStudio.Studio.Create;

/// <summary>
/// Queues an AI Studio render job for the current tenant: gates on the AiStudio module + credit balance,
/// stores the source image, and persists the job as <see cref="AiStudioJobStatus.Queued"/>. The background
/// processor performs the actual render. Returns the new job id.
/// </summary>
/// <remarks>
/// Two source modes, exactly one active: <paramref name="Source"/> (upload path — must be a seekable stream;
/// the endpoint passes the buffered upload stream directly, see the CreateJob endpoint for why it is not
/// copied into a MemoryStream) or <see cref="SourceProductImageId"/> (product path — the stored product photo
/// is copied server-side, no client re-upload).
/// Tenant-scoped: only store-management roles (TenantAdmin/StockOfficer) reach this (endpoint policy),
/// both of which always carry a tenant id, so it is guaranteed present.
/// </remarks>
/// <param name="Channel">Where the output will be published — drives aspect ratio, quality tier, and the
/// per-variation credit cost (<see cref="AiStudioChannels"/>). A required, user-facing choice in both UX modes.</param>
public sealed record CreateAiStudioJobCommand(
    Stream? Source,
    int VariationCount,
    int SceneFamilyId,
    AiStudioChannel Channel
) : ICommand<int>, ITenantScoped, IRequiresModule
{
    // Explicit implementation: ModuleGateBehaviour metadata, not request data — kept off the record's own
    // public surface (and so off the JSON wire format/OpenAPI schema) the same way ICacheInvalidating does.
    TenantModules IRequiresModule.RequiredModule => TenantModules.AiStudio;
    Error IRequiresModule.ModuleNotEnabledError => AiStudioErrors.ModuleNotEnabled;

    // Named so CreateAiStudioJobFromProductRequest.ToCommand() (Api layer) can fall back to the exact same
    // values instead of duplicating the literals — the defaults live in exactly one place.
    public const LightMode DefaultLightMode = LightMode.SoftStudio;
    public const JewelryType DefaultJewelryType = JewelryType.Unknown;
    public const VariationMode DefaultMode = VariationMode.Explore;

    /// <summary>The light-mood axis, independent of the scene tile (playbook §5.5 axis 2). Must be one of the
    /// tile's compatible modes — validated against the catalog here, enforced nowhere else.</summary>
    public LightMode LightMode { get; init; } = DefaultLightMode;

    /// <summary>The jewelry product family — drives type-aware presentation and identity locks (playbook §5.2).
    /// Optional user hint today (Unknown composes type-neutral); the product path and VLM classification fill
    /// it automatically in later phases.</summary>
    public JewelryType JewelryType { get; init; } = DefaultJewelryType;

    /// <summary>Optional pinned composition role; null (default) spreads the channel-ranked roles
    /// (Main/Detail/Scale/Styled) across the set. Only surfaced in the advanced flow.</summary>
    public CompositionRole? PinnedRole { get; init; }

    /// <summary>Explore (default) draws a different concrete scene per variation; Consistent holds one drawn
    /// scene across the set for catalog series (playbook §5.6).</summary>
    public VariationMode Mode { get; init; } = DefaultMode;

    /// <summary>Optional free-text creative direction (advanced flow). Sanitized + folded into every variation's
    /// prompt by the composer. Null/blank when not provided.</summary>
    public string? UserDirection { get; init; }

    /// <summary>"Generate in the style of this image": the library asset whose recipe (scene/lighting/palette/
    /// props) is reproduced on the freshly uploaded product. When set, the scene is derived from that asset
    /// (<see cref="SceneFamilyId"/> is ignored) and the advanced levers above don't apply. Null for a normal render.</summary>
    public int? SourceRecipeAssetId { get; init; }

    /// <summary>Product-path source ("üründen üret"): the <c>ProductImage</c> whose stored full-quality source
    /// is copied server-side as this job's input — the client never re-uploads bytes the platform already
    /// holds. Exactly one of this and <see cref="Source"/> must be set. The product's category also auto-fills
    /// <see cref="JewelryType"/> when the request leaves it Unknown (the FREE detection path — the jeweler's
    /// own category already says what the piece is).</summary>
    public int? SourceProductImageId { get; init; }
}

internal sealed class CreateAiStudioJobCommandHandler(
    IApplicationDbContext dbContext,
    IAiStudioAssetService assets,
    IAiStudioCreditService credits,
    IAiStudioJobQueue jobQueue,
    IProductImageService productImages,
    ICurrentUser currentUser
) : ICommandHandler<CreateAiStudioJobCommand, int>
{
    public async Task<Result<int>> Handle(CreateAiStudioJobCommand request, CancellationToken cancellationToken)
    {
        var tenantId = currentUser.TenantId!.Value; // ITenantScoped + CanManageStore policy guarantee non-null

        // The AiStudio module gate ran in ModuleGateBehaviour before this handler was ever invoked.
        var scene = await ResolveSceneAsync(request, cancellationToken);
        if (scene.IsFailure)
            return Result.Failure<int>(scene.Error);

        // Product path: resolve the gallery image (tenant + soft-delete filtered) and its category BEFORE any
        // side effect, so a bad id / foreign store fails free of cleanup.
        ProductSource? productSource = null;
        if (request.SourceProductImageId is int productImageId)
        {
            var resolved = await ResolveProductSourceAsync(productImageId, cancellationToken);
            if (resolved.IsFailure)
                return Result.Failure<int>(resolved.Error);
            productSource = resolved.Value;
        }

        // Cost = variations × per-channel credit cost — the same formula the processor charges with, read from the
        // single AiStudioChannels source of truth. Checking here fails fast so we never store a source the tenant
        // can't pay to render (and a Premium job isn't under-checked against a Social cost).
        var creditCost = request.VariationCount * AiStudioChannels.CreditCost(request.Channel);
        var balanceCheck = await credits.EnsureSufficientBalanceAsync(tenantId, creditCost, cancellationToken);
        if (balanceCheck.IsFailure)
            return Result.Failure<int>(balanceCheck.Error);

        // Acquire the source bytes: the buffered upload stream, or a server-side copy of the product image's
        // stored full-quality source (no client re-upload). Downloaded before the job row exists, so a storage
        // fault here needs no compensation. The stream is ours only on the product path — the endpoint owns
        // and disposes the upload stream.
        Stream sourceStream;
        if (productSource is not null)
        {
            var download = await productImages.DownloadSourceAsync(productSource.ImageKey, cancellationToken);
            if (download.IsFailure)
                return Result.Failure<int>(download.Error);
            sourceStream = download.Value;
        }
        else
        {
            sourceStream = request.Source!; // validator guarantees Source when no product image id
        }

        // Persist first to get the job id (the source S3 key embeds it). The job is born AwaitingSource — NOT
        // processable — so a crash before the source is stored can't leave a keyless Queued job for the processor.
        var job = NewJob(request, tenantId, scene.Value, ResolveJewelryType(request, productSource));

        Result<string> upload;
        try
        {
            dbContext.AiStudioJobs.Add(job);
            await dbContext.SaveChangesAsync(cancellationToken);

            // Store + validate + normalize the source.
            upload = await assets.UploadSourceAsync(tenantId, job.Id, sourceStream, cancellationToken);
        }
        catch
        {
            // The source could not be stored (a cancelled request, an S3/network fault). Drop the stub so it
            // can't linger as an inert AwaitingSource orphan — nothing sweeps that state — then let the
            // original failure propagate.
            await DropStubJobAsync(job);
            throw;
        }
        finally
        {
            // The stream is fully consumed by UploadSourceAsync and not needed again — release it as soon as
            // that call resolves rather than holding it open across the SaveChanges calls below. Dispose only
            // the stream we created (product path); the endpoint owns and disposes the upload stream.
            if (productSource is not null)
                await sourceStream.DisposeAsync();
        }

        // Same stub cleanup for a returned (non-throwing) storage failure — one drained path, two triggers.
        if (upload.IsFailure)
        {
            await DropStubJobAsync(job);
            return Result.Failure<int>(upload.Error);
        }

        // Source is stored — record its key and promote to Queued so the job only becomes processable now.
        job.SourceImageKey = upload.Value;
        job.MarkQueued();
        await dbContext.SaveChangesAsync(cancellationToken);

        // Enqueue only after the commit above, so the (possibly remote) Hangfire worker always finds a fully
        // persisted, Queued row.
        jobQueue.Enqueue(job.Id);
        return job.Id;
    }

    /// <summary>
    /// Drops the inert <see cref="AiStudioJobStatus.AwaitingSource"/> stub when the source cannot be stored —
    /// whether <c>UploadSourceAsync</c> returned a failure or threw. No-op when the insert never completed
    /// (<c>Id</c> is still 0), so a failed insert leaves nothing to reclaim and the compensation never touches a
    /// broken context or masks the original error. Compensates on <see cref="CancellationToken.None"/>: the
    /// trigger may itself be a cancellation, yet the row must still be reclaimed rather than abort on the same
    /// cancelled token (the link handler's compensation convention).
    /// </summary>
    private async Task DropStubJobAsync(AiStudioJob job)
    {
        if (job.Id == 0)
            return;

        dbContext.AiStudioJobs.Remove(job);
        await dbContext.SaveChangesAsync(CancellationToken.None);
    }

    /// <summary>The product image's stored key plus its category code (for jewelry-type auto-fill).</summary>
    private sealed record ProductSource(string ImageKey, string CategoryCode);

    /// <summary>
    /// Resolves a product-path source. Queried through the tenant + soft-delete filtered Products set
    /// (<c>ProductImage</c> itself carries no TenantId, so a direct lookup would not be tenant-safe);
    /// a StockOfficer is confined to products in their own store — mirroring the product write path.
    /// </summary>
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

    /// <summary>An explicit user hint always wins; an Unknown hint on the product path is auto-filled from the
    /// category code (free, never guesses — an unrecognized code stays Unknown → type-neutral composition).</summary>
    private static JewelryType ResolveJewelryType(CreateAiStudioJobCommand request, ProductSource? productSource) =>
        request.JewelryType == JewelryType.Unknown && productSource is not null
            ? JewelryTypeResolver.FromCategoryCode(productSource.CategoryCode)
            : request.JewelryType;

    /// <summary>
    /// Resolves the scene tile id. Recipe-reuse ("generate in this style") takes it from the source asset's
    /// job — the live, delete-restricted <c>SceneFamilyId</c> FK — in a single indexed join, since the
    /// snapshotted Key exists for provenance, not lookup; that path works even if the tile was later
    /// deactivated (re-using an existing look, not the live catalog) and skips the light-mode check (the
    /// reproduced recipe pins the exact light clause). A normal job validates the client-picked tile against
    /// the catalog, including that the requested light mode is one the tile supports.
    /// </summary>
    private async Task<Result<int>> ResolveSceneAsync(
        CreateAiStudioJobCommand request,
        CancellationToken cancellationToken
    )
    {
        if (request.SourceRecipeAssetId is int sourceAssetId)
        {
            // Tenant-scoped (global filter): a tenant can only reproduce its own renders. Null ⇒ no such asset.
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
            .Select(s => new
            {
                s.Id,
                s.IsActive,
                s.CompatibleLightModes,
            })
            .SingleOrDefaultAsync(cancellationToken);

        if (scene is null)
            return Result.Failure<int>(AiStudioErrors.SceneNotFound(request.SceneFamilyId));
        if (!scene.IsActive)
            return Result.Failure<int>(AiStudioErrors.SceneInactive);
        if (!scene.CompatibleLightModes.Contains(request.LightMode))
            return Result.Failure<int>(AiStudioErrors.LightModeIncompatible);

        return scene.Id;
    }

    private static AiStudioJob NewJob(
        CreateAiStudioJobCommand request,
        int tenantId,
        int sceneFamilyId,
        JewelryType jewelryType
    ) =>
        new()
        {
            TenantId = tenantId,
            VariationCount = request.VariationCount,
            SceneFamilyId = sceneFamilyId,
            // Channel-aware generation inputs, shared across this job's variations and consumed by the composer.
            Channel = request.Channel,
            LightMode = request.LightMode,
            // Explicit hint, or the category-derived type on the product path (ResolveJewelryType).
            JewelryType = jewelryType,
            PinnedRole = request.PinnedRole,
            Mode = request.Mode,
            // Blank free-text → null so the composer's sanitize path and the DB both see a clean absent value.
            UserDirection = string.IsNullOrWhiteSpace(request.UserDirection) ? null : request.UserDirection.Trim(),
            // Recipe-reuse: the runner loads this asset's recipe and reproduces its look on the new product.
            SourceRecipeAssetId = request.SourceRecipeAssetId,
            Status = AiStudioJobStatus.AwaitingSource,
        };
}
