using System.Text.Json.Serialization;
using KuyumSmart.Application.Products.Common;
using KuyumSmart.Domain.Products;
using Microsoft.AspNetCore.Http;

namespace KuyumSmart.Application.Products.UpdateProduct;

public sealed record UpdateProductCommand : ICommand, ITenantScoped, ICacheInvalidating, IProductFormCommand
{
    /// <summary>Product ID from route parameter. Set by endpoint, not from form data.</summary>
    [JsonIgnore]
    public int Id { get; init; }

    /// <summary>
    /// Ignored when <see cref="RegenerateCode"/> is <c>true</c>;
    /// otherwise required and must be unique within the tenant.
    /// </summary>
    public string Code { get; init; } = string.Empty;

    /// <summary>Required when <see cref="PricingMode"/> is <c>GramBased</c>. Null for FixedCost products.</summary>
    public Karat? Purity { get; init; }

    /// <summary>
    /// Physical scale weight in grams (tartı ağırlığı). Shown on labels. Informational only.
    /// Required when <see cref="PricingMode"/> is <c>GramBased</c>. Null for FixedCost products.
    /// </summary>
    public decimal? GrossWeight { get; init; }

    /// <summary>
    /// Net weight used for all calculations (price, pure-gold grams). Defaults to GrossWeight.
    /// Required when <see cref="PricingMode"/> is <c>GramBased</c>. Null for FixedCost products.
    /// </summary>
    public decimal? NetWeight { get; init; }

    /// <summary>
    /// Workmanship (işçilik) as a decimal fraction (0–0.999).
    /// Frontend stores milyem (0–999) and divides by 1000 before sending.
    /// Required when <see cref="PricingMode"/> is <c>GramBased</c>. Null for FixedCost products.
    /// </summary>
    public decimal? Workmanship { get; init; }

    /// <summary>Pricing mode: weight-based (GramBased) or a fixed cost basis (FixedCost).</summary>
    public PricingMode PricingMode { get; init; } = PricingMode.GramBased;

    /// <summary>Precious metal type. Determines which gram rate is used for price calculation. Required for GramBased products; null for FixedCost.</summary>
    public MetalType? MetalType { get; init; }

    /// <summary>
    /// Fixed cost basis (maliyet fiyatı). Selling price = FixedCost × (1 + ProfitMargin%).
    /// Required when <see cref="PricingMode"/> is <c>FixedCost</c>. Null for GramBased products.
    /// Can be changed freely during updates — there is no re-snapshot restriction.
    /// </summary>
    public decimal? FixedCost { get; init; }

    /// <summary>Currency of the fixed cost. Required when <see cref="PricingMode"/> is <c>FixedCost</c>.</summary>
    public DisplayCurrency? FixedCostCurrency { get; init; }

    /// <summary>Profit margin percentage (must be ≥ 0). Example: 15.00 means 15% markup.</summary>
    public decimal ProfitMargin { get; init; }

    /// <summary>Optional product name (ürün adı), e.g. "Figaro Bileklik".</summary>
    public string? ProductName { get; init; }
    public string? Description { get; init; }
    public int CategoryId { get; init; }
    public int StoreId { get; init; }
    public ProductState State { get; init; }

    /// <summary>Sale price. Required when <see cref="State"/> is <c>Sold</c>.</summary>
    public decimal? SoldPrice { get; init; }

    /// <summary>Currency of the sale price. Required when <see cref="State"/> is <c>Sold</c>.</summary>
    public DisplayCurrency? SoldCurrencyCode { get; init; }

    public bool IsPublic { get; init; }

    /// <summary>
    /// Optional legacy/external barcode. Must be unique within the tenant if provided.
    /// </summary>
    public string? CustomBarcode { get; init; }

    /// <summary>
    /// Optional physical measurement (e.g. ring size, necklace length in cm).
    /// Required when the selected category has a <c>MeasurementType</c> other than <c>None</c>.
    /// Ignored (set to null) when the category's <c>MeasurementType == None</c>.
    /// </summary>
    public decimal? MeasurementValue { get; init; }

    /// <summary>
    /// New images to upload via multipart/form-data.
    /// Required when <see cref="ImageOrder"/> contains <c>"new:X"</c> references.
    /// </summary>
    public IReadOnlyList<IFormFile>? NewImages { get; init; }

    /// <summary>
    /// Ordered list defining the final image sequence, mixing new and existing images.
    /// Format: <c>["existing:5", "new:0", "existing:3", "new:1"]</c> where:
    /// <list type="bullet">
    ///   <item><c>"existing:X"</c> — keep existing image with DB id X at this position.</item>
    ///   <item><c>"new:X"</c> — insert <c>NewImages[X]</c> at this position.</item>
    /// </list>
    /// Images not referenced here are deleted from the DB and S3.
    /// </summary>
    public IReadOnlyList<string>? ImageOrder { get; init; }

    /// <summary>
    /// When <c>true</c>, all product images are deleted. <see cref="ImageOrder"/> is ignored.
    /// </summary>
    public bool DeleteAllImages { get; init; }

    /// <summary>
    /// When <c>true</c>, a new sequential code is auto-generated for the updated category.
    /// <see cref="Code"/> is ignored.
    /// </summary>
    public bool RegenerateCode { get; init; }

    IReadOnlyCollection<string> ICacheInvalidating.InvalidationTags => [CacheTags.TenantReport];
}

internal sealed class UpdateProductCommandHandler(
    IApplicationDbContext context,
    ICurrentUser currentUser,
    IS3ImageService s3ImageService
) : ICommandHandler<UpdateProductCommand>
{
    public async Task<Result> Handle(UpdateProductCommand request, CancellationToken cancellationToken)
    {
        var tenantId = currentUser.TenantId!.Value;

        // ── 1. Load product (with images for order/delete operations) ──────────
        var product = await context
            .Products.Include(p => p.Images)
            .FirstOrDefaultAsync(p => p.Id == request.Id, cancellationToken);

        if (product is null)
            return Result.Failure(ProductErrors.NotFound(request.Id));

        // StockOfficer can only modify products in their own store.
        if (currentUser.IsStockOfficer && product.StoreId != currentUser.StoreId)
            return Result.Failure(ProductErrors.StoreForbidden);

        // ── 2. Load lookups (fail fast before any mutating work) ───────────────
        var category = await context.Categories.FirstOrDefaultAsync(c => c.Id == request.CategoryId, cancellationToken);
        if (category is null)
            return Result.Failure(ProductErrors.CategoryNotFound);

        var storeExists = await context.Stores.AnyAsync(s => s.Id == request.StoreId, cancellationToken);
        if (!storeExists)
            return Result.Failure(ProductErrors.UpdateStoreNotFound);

        // ── 3. Resolve product code ────────────────────────────────────────────
        string normalizedCode;
        if (request.RegenerateCode)
        {
            // Auto-generate for the (possibly new) category — same loop as Create.
            // Excludes self (p.Id != request.Id) so a regeneration within the same category works.
            do
            {
                var seq = await ProductHandlerHelpers.NextSequenceAsync(
                    context,
                    tenantId,
                    request.CategoryId,
                    cancellationToken
                );
                normalizedCode = $"{category.Code}-{seq:D5}";
            } while (
                await context
                    .Products.WithDeleted()
                    .AnyAsync(p => p.Code == normalizedCode && p.Id != request.Id, cancellationToken)
            );
        }
        else
        {
            normalizedCode = request.Code.Trim();
            // Only check uniqueness when the code has actually changed (exclude self).
            if (product.Code != normalizedCode)
            {
                var codeExists = await context.Products.AnyAsync(
                    p => p.Code == normalizedCode && p.Id != request.Id,
                    cancellationToken
                );
                if (codeExists)
                    return Result.Failure(ProductErrors.CodeAlreadyExists(normalizedCode));
            }
        }

        // ── 4. Validate barcode uniqueness ─────────────────────────────────────
        var normalizedBarcode = string.IsNullOrWhiteSpace(request.CustomBarcode) ? null : request.CustomBarcode.Trim();

        if (normalizedBarcode is not null && normalizedBarcode != product.CustomBarcode)
        {
            var barcodeExists = await context.Products.AnyAsync(
                p => p.CustomBarcode == normalizedBarcode && p.Id != request.Id,
                cancellationToken
            );
            if (barcodeExists)
                return Result.Failure(ProductErrors.CustomBarcodeAlreadyExists(normalizedBarcode));
        }

        // ── 5. Validate measurement ────────────────────────────────────────────
        var measurementResult = ProductHandlerHelpers.ValidateMeasurement(category, request.MeasurementValue);
        if (measurementResult.IsFailure)
            return Result.Failure(measurementResult.Error);

        // ── 6. Apply field changes ─────────────────────────────────────────────
        // Pricing, sale-state transitions, and general scalar fields — all explicit,
        // no Mapster involved (Update modifies an existing tracked entity).
        ProductHandlerHelpers.ApplyPricingMode(product, request);
        ApplySaleTransition(product, request);

        product.CategoryId = request.CategoryId;
        product.StoreId = request.StoreId;
        product.MeasurementValue = measurementResult.Value;
        product.ProductName = string.IsNullOrWhiteSpace(request.ProductName) ? null : request.ProductName.Trim();
        product.Description = string.IsNullOrWhiteSpace(request.Description) ? null : request.Description.Trim();
        product.State = request.State;
        product.IsPublic = request.IsPublic;
        product.Code = normalizedCode;
        product.CustomBarcode = normalizedBarcode;

        // ── 7. Persist inside a transaction ────────────────────────────────────
        // All validation is complete above — start the transaction as late as possible.
        using var transaction = await context.BeginTransactionAsync(cancellationToken);

        // Image updates run inside the transaction so a partial S3 upload is never
        // committed without its corresponding DB row.
        var imageResult = await ProcessImageUpdatesAsync(product, request);
        if (imageResult.IsFailure)
            return imageResult;

        await context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return Result.Success();
    }

    /// <summary>
    /// Handles all three sale-state transitions:
    /// <list type="bullet">
    ///   <item>Not sold → Sold: sets all sale metadata including <c>SoldAt</c> / <c>SoldBy</c>.</item>
    ///   <item>Sold → Sold: allows price/currency correction; preserves original <c>SoldAt</c> / <c>SoldBy</c>.</item>
    ///   <item>Sold → Not sold: clears all sale metadata.</item>
    /// </list>
    /// For brand-new products (no prior state) see <c>CreateProductCommandHandler.ApplySaleMetadata</c>.
    /// </summary>
    private void ApplySaleTransition(Product product, UpdateProductCommand request)
    {
        if (request.State == ProductState.Sold)
        {
            product.SoldPrice = request.SoldPrice!.Value;
            product.SoldCurrencyCode = request.SoldCurrencyCode!.Value;

            if (product.State != ProductState.Sold)
            {
                // First-time sale — stamp when and by whom.
                product.SoldAt = DateTimeOffset.UtcNow;
                product.SoldByUserId = currentUser.UserId;
                product.SoldByUserFullName = $"{currentUser.FirstName} {currentUser.LastName}".Trim();
            }
            // Already sold → only price/currency can be corrected; preserve SoldAt / SoldByUser.
        }
        else if (product.State == ProductState.Sold)
        {
            // Transitioning away from Sold — wipe all sale metadata.
            product.SoldPrice = null;
            product.SoldCurrencyCode = null;
            product.SoldAt = null;
            product.SoldByUserId = null;
            product.SoldByUserFullName = null;
        }
        // Not sold → not sold: no-op.
    }

    // ── Image management ───────────────────────────────────────────────────────
    // Processing order is intentional: delete first, then upload, then apply order.
    // This prevents orphaned S3 files and ensures we never exceed image limits.

    private async Task<Result> ProcessImageUpdatesAsync(Product product, UpdateProductCommand request)
    {
        var deleteResult = await DeleteRemovedImagesAsync(product, request);
        if (deleteResult.IsFailure)
            return deleteResult;

        var uploadResult = await UploadNewImagesAsync(product.Id, request.NewImages);
        if (uploadResult.IsFailure)
            return uploadResult;

        return ApplyImageOrder(product, request, uploadResult.Value);
    }

    private async Task<Result> DeleteRemovedImagesAsync(Product product, UpdateProductCommand request)
    {
        // No image changes requested — skip.
        if (!request.DeleteAllImages && (request.ImageOrder is null || request.ImageOrder.Count == 0))
            return Result.Success();

        var toDelete = request.DeleteAllImages ? [.. product.Images] : GetImagesToDelete(product, request.ImageOrder!);

        return toDelete.Count == 0 ? Result.Success() : await DeleteImagesFromS3AndDbAsync(toDelete);
    }

    /// <summary>Returns images present on the product but absent from the requested order.</summary>
    private static List<ProductImage> GetImagesToDelete(Product product, IReadOnlyList<string> imageOrder)
    {
        var keepIds = imageOrder
            .Select(ImageOrderParser.Parse)
            .Where(r => r.IsSuccess && r.Value.IsExisting)
            .Select(r => r.Value.Id)
            .ToHashSet();

        return product.Images.Where(img => !keepIds.Contains(img.Id)).ToList();
    }

    private async Task<Result> DeleteImagesFromS3AndDbAsync(List<ProductImage> images)
    {
        var keys = images.Select(img => img.ImageKey).ToList();
        var result = await s3ImageService.DeleteProductImagesAsync(keys);

        if (result.IsFailure)
            return Result.Failure(result.Error);

        if (result.Value.FailedKeys.Count > 0)
            return Result.Failure(ProductErrors.ImageDeletionPartialFailure(result.Value.FailedKeys.Count, keys.Count));

        context.ProductImages.RemoveRange(images);
        return Result.Success();
    }

    private async Task<Result<List<string>>> UploadNewImagesAsync(int productId, IReadOnlyList<IFormFile>? newImages)
    {
        if (newImages is null || newImages.Count == 0)
            return Result.Success(new List<string>());

        var uploadTasks = newImages.Select(async file =>
        {
            await using var stream = file.OpenReadStream();
            return await s3ImageService.UploadProductImageAsync(
                currentUser.TenantId!.Value,
                productId,
                stream,
                file.FileName
            );
        });

        var results = await Task.WhenAll(uploadTasks);
        var failure = results.FirstOrDefault(r => r.IsFailure);

        return failure is not null
            ? Result.Failure<List<string>>(failure.Error)
            : Result.Success(results.Select(r => r.Value).ToList());
    }

    /// <summary>
    /// Validates and applies the final image order: updates <c>DisplayOrder</c> on existing images
    /// and creates <see cref="ProductImage"/> rows for newly uploaded ones.
    /// </summary>
    private Result ApplyImageOrder(Product product, UpdateProductCommand request, List<string> newImageKeys)
    {
        if (request.ImageOrder is null || request.ImageOrder.Count == 0 || request.DeleteAllImages)
            return Result.Success();

        var orderedItems = new List<(bool isExisting, int id, int displayOrder)>(request.ImageOrder.Count);

        for (var i = 0; i < request.ImageOrder.Count; i++)
        {
            var parseResult = ImageOrderParser.Parse(request.ImageOrder[i]);
            if (parseResult.IsFailure)
                return Result.Failure(parseResult.Error);

            var (isExisting, id) = parseResult.Value;

            if (isExisting && product.Images.All(img => img.Id != id))
                return Result.Failure(ProductErrors.ImageNotFoundInRemaining(id));

            if (!isExisting && (id < 0 || id >= newImageKeys.Count))
                return Result.Failure(ProductErrors.InvalidImageOrderFormat);

            orderedItems.Add((isExisting, id, i + 1));
        }

        foreach (var (isExisting, id, displayOrder) in orderedItems)
        {
            if (isExisting)
            {
                product.Images.First(img => img.Id == id).DisplayOrder = displayOrder;
            }
            else
            {
                context.ProductImages.Add(
                    new ProductImage
                    {
                        ProductId = product.Id,
                        ImageKey = newImageKeys[id],
                        DisplayOrder = displayOrder,
                        OriginalFileName = request.NewImages![id].FileName,
                    }
                );
            }
        }

        return Result.Success();
    }
}

// ── Image order format helpers ─────────────────────────────────────────────────
// These are Update-specific: Create uses a simpler ordered array with no mixed-source ordering.

internal static class ImageOrderFormat
{
    public const string ExistingPrefix = "existing:";
    public const string NewPrefix = "new:";
}

internal static class ImageOrderParser
{
    /// <summary>
    /// Parses an image order token into its source type and id/index.
    /// Returns <c>(IsExisting: true, Id: dbId)</c> for <c>"existing:X"</c>
    /// and <c>(IsExisting: false, Id: arrayIndex)</c> for <c>"new:X"</c>.
    /// </summary>
    public static Result<(bool IsExisting, int Id)> Parse(string item)
    {
        if (
            item.StartsWith(ImageOrderFormat.ExistingPrefix, StringComparison.Ordinal)
            && int.TryParse(item.AsSpan(ImageOrderFormat.ExistingPrefix.Length), out var existingId)
        )
        {
            return Result.Success((true, existingId));
        }

        if (
            item.StartsWith(ImageOrderFormat.NewPrefix, StringComparison.Ordinal)
            && int.TryParse(item.AsSpan(ImageOrderFormat.NewPrefix.Length), out var newIndex)
        )
        {
            return Result.Success((false, newIndex));
        }

        return Result.Failure<(bool, int)>(ProductErrors.InvalidImageOrderFormat);
    }
}
