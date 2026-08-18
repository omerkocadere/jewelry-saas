using KuyumSmart.Application.Common.Interfaces.AiStudio;
using KuyumSmart.Application.Products.Common;
using KuyumSmart.Domain.AiStudio.Studio;
using KuyumSmart.Domain.AiStudio.Studio.Events;
using KuyumSmart.Domain.Products;

namespace KuyumSmart.Application.AiStudio.Studio.Link;

/// <summary>
/// Copies a rendered library asset into a product's image gallery, reusing the standard product-image
/// pipeline (validate → EXIF strip → 3 WebP thumbnails + lossless source → S3). Tenant-scoped: the global
/// query filter guarantees both the asset and the product belong to the caller's tenant. Linking is a
/// copy, not a move — the asset stays in the library — and costs 0 credits.
/// Two placements: append (default; rejected with 409 when the gallery is full) or replace — when
/// <paramref name="ReplaceProductImageId"/> names an existing gallery image, the new image takes over its
/// slot (same DisplayOrder) and the old one is removed. Replacement is always the USER'S explicit pick —
/// the system never auto-deletes a gallery image.
/// Returns the product's full, freshly-signed image list — the caller (AI Studio create page) patches its
/// local product copy with it instead of re-fetching the whole product (price calc, exchange rates, category
/// localization — all irrelevant to "did the gallery change") on every link/replace click.
/// </summary>
public sealed record LinkAiStudioAssetToProductCommand(int AssetId, int ProductId, int? ReplaceProductImageId = null)
    : ICommand<IReadOnlyList<ProductImageDto>>,
        ITenantScoped,
        ICacheInvalidating
{
    IReadOnlyCollection<string> ICacheInvalidating.InvalidationTags => [CacheTags.TenantReport];
}

internal sealed class LinkAiStudioAssetToProductCommandHandler(
    IApplicationDbContext dbContext,
    ICurrentUser currentUser,
    IAiStudioAssetService assets,
    IProductImageService productImages,
    IOptions<ImageOptions> imageOptions,
    ICloudFrontSigningService cfSigningService,
    AiStudioAssetEventNotifier eventNotifier
) : ICommandHandler<LinkAiStudioAssetToProductCommand, IReadOnlyList<ProductImageDto>>
{
    public async Task<Result<IReadOnlyList<ProductImageDto>>> Handle(
        LinkAiStudioAssetToProductCommand request,
        CancellationToken cancellationToken
    )
    {
        var tenantId = currentUser.TenantId!.Value;

        // ── 1. Load asset (tenant-filtered by the global query filter) ──────────
        var asset = await dbContext
            .AiStudioAssets.AsNoTracking()
            .FirstOrDefaultAsync(a => a.Id == request.AssetId, cancellationToken);
        if (asset is null)
            return Result.Failure<IReadOnlyList<ProductImageDto>>(AiStudioErrors.AssetNotFound(request.AssetId));

        // ── 2. Load product with its images (limit check + next display order) ──
        var product = await dbContext
            .Products.Include(p => p.Images)
            .FirstOrDefaultAsync(p => p.Id == request.ProductId, cancellationToken);
        if (product is null)
            return Result.Failure<IReadOnlyList<ProductImageDto>>(ProductErrors.NotFound(request.ProductId));

        // StockOfficer can only link assets into products in their own store (mirrors the product write
        // path). TenantAdmin has no StoreId and is unrestricted within the tenant.
        if (currentUser.IsStockOfficer && product.StoreId != currentUser.StoreId)
            return Result.Failure<IReadOnlyList<ProductImageDto>>(ProductErrors.StoreForbidden);

        // Replace mode: the target slot must exist on THIS product (it may have been deleted from another
        // tab between picking and confirming). Append mode: enforce the gallery limit instead — a replace
        // never changes the count, so the limit doesn't apply there.
        ProductImage? replaced = null;
        if (request.ReplaceProductImageId is int replaceId)
        {
            replaced = product.Images.FirstOrDefault(i => i.Id == replaceId);
            if (replaced is null)
                return Result.Failure<IReadOnlyList<ProductImageDto>>(AiStudioErrors.ReplaceTargetNotFound(replaceId));
        }
        else
        {
            var maxImages = imageOptions.Value.MaxImageCount;
            if (product.Images.Count >= maxImages)
                return Result.Failure<IReadOnlyList<ProductImageDto>>(
                    AiStudioErrors.ProductImageLimitReached(maxImages)
                );
        }

        // ── 3. Fetch the stored variation bytes (byte-exact WebP, no re-encode) ─
        //      Deliberately NOT the JPEG export path: these bytes go straight into the product-image
        //      pipeline, which re-encodes to WebP itself — routing them through JPEG on the way would
        //      spend a whole lossy generation to arrive at the same place.
        var download = await assets.FetchAsync(asset.AssetKey, cancellationToken);
        if (download.IsFailure)
            return Result.Failure<IReadOnlyList<ProductImageDto>>(download.Error);

        // ── 4. Upload through the product-image pipeline (S3 side effect) ───────
        // The upload is a non-idempotent side effect, so it runs once here — before (and outside) the DB
        // write that the execution strategy may auto-retry. productId is known, so the key is well-formed.
        await using var stream = download.Value;
        var fileName = $"ai-studio-{asset.JobId}-v{asset.VariationNumber}.webp";

        var upload = await productImages.UploadProductImageAsync(
            tenantId,
            product.Id,
            stream,
            fileName,
            cancellationToken
        );
        if (upload.IsFailure)
            return Result.Failure<IReadOnlyList<ProductImageDto>>(upload.Error);

        // ── 5. Persist the row — a single SaveChanges (EF wraps it in an implicit transaction and the
        //       execution strategy auto-retries it, so no manual transaction is needed). If it fails, delete
        //       the just-uploaded object so it doesn't orphan (there is no bucket-scanning reconciliation).
        //       Compensation uses CancellationToken.None: the failure may itself be a cancellation, and the
        //       cleanup must still run rather than abort on the same cancelled token.
        //       Replace inherits the old slot's DisplayOrder (replacing the primary keeps the new image
        //       primary); append takes the next free slot. Old row removal + new row insert share the one
        //       SaveChanges — an atomic swap, never an intermediate 4-image state.
        var displayOrder =
            replaced?.DisplayOrder ?? (product.Images.Count == 0 ? 1 : product.Images.Max(img => img.DisplayOrder) + 1);
        if (replaced is not null)
            dbContext.ProductImages.Remove(replaced);

        var newImage = new ProductImage
        {
            ProductId = product.Id,
            ImageKey = upload.Value,
            DisplayOrder = displayOrder,
            OriginalFileName = fileName,
        };
        dbContext.ProductImages.Add(newImage);

        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch
        {
            await productImages.DeleteProductImagesAsync([upload.Value], CancellationToken.None);
            throw;
        }

        // Post-commit analytics: linking into a product gallery is the strongest "this image works" vote.
        await eventNotifier.NotifyAsync(asset, AiStudioAssetEventType.LinkedToProduct);

        // The swap is committed — only now is the replaced image's storage reclaimed (pointer-swap-before-
        // delete). Best-effort with CancellationToken.None: a failed delete leaves a cost-only orphan,
        // never a gallery row pointing at missing objects. Fired alongside the in-memory response build
        // below rather than awaited first — the S3 delete has no bearing on those DTOs, so there is no
        // reason to block CPU-only work behind an unrelated network round trip.
        var deleteReplacedTask = replaced is not null
            ? productImages.DeleteProductImagesAsync([replaced.ImageKey], CancellationToken.None)
            : Task.CompletedTask;

        // product.Images already reflects the swap — no filtering needed. Both fixups ran synchronously, in
        // memory: Add(newImage) linked it into this tracked, loaded collection (its FK was set in the
        // initializer and `product` was already tracked), and Remove(replaced) stripped `replaced` back out of
        // it. EF Core removes references to a Deleted entity from the navigations of OTHER tracked entities at
        // Remove() time — not at SaveChanges — so `product` (the untouched principal) has already dropped the
        // deleted slot ("Deleting an entity", EF Core change-tracking docs). Append mode has nothing to strip.
        var updatedImages = product.Images.OrderBy(i => i.DisplayOrder).Adapt<List<ProductImageDto>>();
        ProductEnrichment.SignDetailImages(updatedImages, cfSigningService);

        await deleteReplacedTask;
        return updatedImages;
    }
}
