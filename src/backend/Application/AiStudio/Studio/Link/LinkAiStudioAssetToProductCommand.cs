using KuyumSmart.Application.Common.Interfaces.AiStudio;
using KuyumSmart.Domain.AiStudio.Studio;
using KuyumSmart.Domain.Products;

namespace KuyumSmart.Application.AiStudio.Studio.Link;

/// <summary>
/// Copies a rendered library asset into a product's image gallery, reusing the standard product-image
/// pipeline (validate → EXIF strip → 3 WebP thumbnails + lossless source → S3). Tenant-scoped: the global
/// query filter guarantees both the asset and the product belong to the caller's tenant. Linking is a
/// copy, not a move — the asset stays in the library — and costs 0 credits.
/// </summary>
public sealed record LinkAiStudioAssetToProductCommand(int AssetId, int ProductId)
    : ICommand,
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
    IOptions<ImageOptions> imageOptions
) : ICommandHandler<LinkAiStudioAssetToProductCommand>
{
    public async Task<Result> Handle(LinkAiStudioAssetToProductCommand request, CancellationToken cancellationToken)
    {
        var tenantId = currentUser.TenantId!.Value;

        // ── 1. Load asset (tenant-filtered by the global query filter) ──────────
        var asset = await dbContext
            .AiStudioAssets.AsNoTracking()
            .FirstOrDefaultAsync(a => a.Id == request.AssetId, cancellationToken);
        if (asset is null)
            return Result.Failure(AiStudioErrors.AssetNotFound(request.AssetId));

        // ── 2. Load product with its images (limit check + next display order) ──
        var product = await dbContext
            .Products.Include(p => p.Images)
            .FirstOrDefaultAsync(p => p.Id == request.ProductId, cancellationToken);
        if (product is null)
            return Result.Failure(ProductErrors.NotFound(request.ProductId));

        // StockOfficer can only link assets into products in their own store (mirrors the product write
        // path). TenantAdmin has no StoreId and is unrestricted within the tenant.
        if (currentUser.IsStockOfficer && product.StoreId != currentUser.StoreId)
            return Result.Failure(ProductErrors.StoreForbidden);

        var maxImages = imageOptions.Value.MaxImageCount;
        if (product.Images.Count >= maxImages)
            return Result.Failure(AiStudioErrors.ProductImageLimitReached(maxImages));

        // ── 3. Fetch the stored variation bytes (original, full quality) ────────
        var download = await assets.DownloadResizedAsync(asset.AssetKey, maxSize: null, cancellationToken);
        if (download.IsFailure)
            return Result.Failure(download.Error);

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
            return Result.Failure(upload.Error);

        // ── 5. Persist the row — a single SaveChanges (EF wraps it in an implicit transaction and the
        //       execution strategy auto-retries it, so no manual transaction is needed). If it fails, delete
        //       the just-uploaded object so it doesn't orphan (there is no bucket-scanning reconciliation).
        //       Compensation uses CancellationToken.None: the failure may itself be a cancellation, and the
        //       cleanup must still run rather than abort on the same cancelled token.
        var nextOrder = product.Images.Count == 0 ? 1 : product.Images.Max(img => img.DisplayOrder) + 1;

        dbContext.ProductImages.Add(
            new ProductImage
            {
                ProductId = product.Id,
                ImageKey = upload.Value,
                DisplayOrder = nextOrder,
                OriginalFileName = fileName,
            }
        );

        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch
        {
            await productImages.DeleteProductImagesAsync([upload.Value], CancellationToken.None);
            throw;
        }

        return Result.Success();
    }
}
