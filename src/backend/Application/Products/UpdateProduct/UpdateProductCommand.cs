using System.Text.Json.Serialization;
using KuyumSmart.Domain.Products;
using Microsoft.AspNetCore.Http;

namespace KuyumSmart.Application.Products.UpdateProduct;

public sealed record UpdateProductCommand : ICommand, ITenantScoped, ICacheInvalidating
{
    /// <summary>
    /// Product ID from route parameter. Set by endpoint, not from form data.
    /// </summary>
    [JsonIgnore]
    public int Id { get; init; }

    public string Code { get; init; } = string.Empty;

    /// <summary>
    /// Required when PricingMode is GramBased. Null for FixedCost products.
    /// </summary>
    public Karat? Purity { get; init; }

    /// <summary>
    /// Physical scale weight in grams (tartı ağırlığı). Shown on labels. Informational only.
    /// Required when PricingMode is GramBased. Null for FixedCost products.
    /// </summary>
    public decimal? GrossWeight { get; init; }

    /// <summary>
    /// Net weight used for all calculations (price, pure-gold grams). Defaults to GrossWeight.
    /// Required when PricingMode is GramBased. Null for FixedCost products.
    /// </summary>
    public decimal? NetWeight { get; init; }

    /// <summary>
    /// Workmanship (işçilik). Added on top of the fineness coefficient for the selected karat to compute the total cost.
    /// Range: 0 to 0.999 (decimal fraction). Frontend stores this as milyem (0–999) and divides by 1000 before sending.
    /// Required when PricingMode is GramBased. Null for FixedCost products.
    /// </summary>
    public decimal? Workmanship { get; init; }

    /// <summary>
    /// Pricing mode: GramBased (gram bazlı, weight-based) or FixedCost (fixed cost basis).
    /// </summary>
    public PricingMode PricingMode { get; init; } = PricingMode.GramBased;

    /// <summary>
    /// Precious metal type. Determines which gram rate is used for price calculation.
    /// Required when PricingMode is GramBased.
    /// </summary>
    public MetalType MetalType { get; init; } = MetalType.Gold;

    /// <summary>
    /// Fixed cost basis (maliyet fiyatı). Selling price = FixedCost × (1 + ProfitMargin%).
    /// Required when PricingMode is FixedCost. Null for GramBased products.
    /// </summary>
    public decimal? FixedCost { get; init; }

    /// <summary>
    /// Currency of the fixed cost. Required when PricingMode is FixedCost.
    /// Can be changed freely during updates — there is no re-snapshot restriction.
    /// </summary>
    public DisplayCurrency? FixedCostCurrency { get; init; }

    /// <summary>
    /// Profit margin percentage (must be > 0).
    /// Example: 15.00 means 15% markup.
    /// </summary>
    public decimal ProfitMargin { get; init; }

    /// <summary>Optional product name (ürün adı), e.g. "Figaro Bileklik".</summary>
    public string? ProductName { get; init; }
    public string? Description { get; init; }
    public int CategoryId { get; init; }
    public int StoreId { get; init; }
    public ProductState State { get; init; }

    /// <summary>
    /// Sale price. Required when State is Sold.
    /// </summary>
    public decimal? SoldPrice { get; init; }

    /// <summary>
    /// Currency of the sale price. Required when State is Sold.
    /// </summary>
    public DisplayCurrency? SoldCurrencyCode { get; init; }

    public bool IsPublic { get; init; }

    /// <summary>
    /// Optional legacy/external barcode. Must be unique within tenant if provided.
    /// </summary>
    public string? CustomBarcode { get; init; }

    /// <summary>
    /// New images to upload. Uploaded via multipart/form-data.
    /// Required when ImageOrder contains "new:X" references.
    /// </summary>
    public IReadOnlyList<IFormFile>? NewImages { get; init; }

    /// <summary>
    /// Ordered list defining final image sequence with mixed new/existing images.
    /// Format: ["existing:5", "new:0", "existing:3", "new:1"] where:
    /// - "existing:X" = keep existing image with ID X at this position
    /// - "new:X" = insert NewImages[X] at this position
    /// Images not in this list will be deleted from DB and S3.
    /// </summary>
    public IReadOnlyList<string>? ImageOrder { get; init; }

    /// <summary>
    /// Explicit flag to delete all product images. When true, ImageOrder is ignored.
    /// </summary>
    public bool DeleteAllImages { get; init; }

    /// <summary>
    /// When true, a new sequential code is auto-generated for the updated category.
    /// The Code field is ignored when this is set to true.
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
        var product = await context
            .Products.Include(p => p.Images)
            .FirstOrDefaultAsync(p => p.Id == request.Id, cancellationToken);

        if (product is null)
        {
            return Result.Failure(ProductErrors.NotFound(request.Id));
        }

        var category = await context.Categories.FirstOrDefaultAsync(c => c.Id == request.CategoryId, cancellationToken);
        if (category is null)
        {
            return Result.Failure(ProductErrors.CategoryNotFound);
        }

        var storeExists = await context.Stores.AnyAsync(s => s.Id == request.StoreId, cancellationToken);
        if (!storeExists)
        {
            return Result.Failure(ProductErrors.UpdateStoreNotFound);
        }

        // Determine the product code: re-generate sequentially for the new category, or validate the explicit value.
        string normalizedCode;
        if (request.RegenerateCode)
        {
            var tenantId = currentUser.TenantId!.Value;
            do
            {
                var seq = await NextSequenceAsync(tenantId, request.CategoryId, cancellationToken);
                normalizedCode = $"{category.Code}-{seq:D5}";
            } while (
                await context
                    .Products.WithDeleted()
                    .AnyAsync(p => p.Code == normalizedCode && p.Id != request.Id, cancellationToken)
            );
        }
        else
        {
            // Normalize code (trim whitespace) so Create and Update are consistent.
            normalizedCode = request.Code.Trim();

            // Validate code uniqueness if code has changed (exclude self from check)
            if (product.Code != normalizedCode)
            {
                var codeExists = await context.Products.AnyAsync(
                    p => p.Code == normalizedCode && p.Id != request.Id,
                    cancellationToken
                );

                if (codeExists)
                {
                    return Result.Failure(ProductErrors.CodeAlreadyExists(normalizedCode));
                }
            }
        }

        // Validate CustomBarcode uniqueness within tenant if changed (exclude self)
        var normalizedBarcode = string.IsNullOrWhiteSpace(request.CustomBarcode) ? null : request.CustomBarcode.Trim();

        if (normalizedBarcode is not null && normalizedBarcode != product.CustomBarcode)
        {
            var barcodeExists = await context.Products.AnyAsync(
                p => p.CustomBarcode == normalizedBarcode && p.Id != request.Id,
                cancellationToken
            );

            if (barcodeExists)
            {
                return Result.Failure(ProductErrors.CustomBarcodeAlreadyExists(normalizedBarcode));
            }
        }

        using var transaction = await context.BeginTransactionAsync(cancellationToken);

        // Apply mode-specific field assignment with mode-transition logic
        if (request.PricingMode == PricingMode.FixedCost)
        {
            product.FixedCostInfo = new FixedCostInfo(request.FixedCost!.Value, request.FixedCostCurrency!.Value);
            product.Purity = Karat.None;
            product.GrossWeight = null;
            product.NetWeight = null;
            product.Workmanship = null;
        }
        else // GramBased
        {
            product.Purity = request.Purity!.Value;
            product.GrossWeight = request.GrossWeight!.Value;
            product.NetWeight = request.NetWeight!.Value;
            product.Workmanship = request.Workmanship!.Value;
            product.FixedCostInfo = null;
        }

        product.MetalType = request.MetalType;
        product.PricingMode = request.PricingMode;
        product.ProfitMargin = request.ProfitMargin;
        product.CategoryId = request.CategoryId;
        product.StoreId = request.StoreId;
        product.ProductName = string.IsNullOrWhiteSpace(request.ProductName) ? null : request.ProductName.Trim();
        product.Description = string.IsNullOrWhiteSpace(request.Description) ? null : request.Description.Trim();

        // Handle sale metadata transitions
        if (request.State == ProductState.Sold)
        {
            product.SoldPrice = request.SoldPrice!.Value;
            product.SoldCurrencyCode = request.SoldCurrencyCode!.Value;
            if (product.State != ProductState.Sold)
            {
                // Transitioning to Sold — record timestamp and seller
                product.SoldAt = DateTimeOffset.UtcNow;
                product.SoldByUserId = currentUser.UserId;
                product.SoldByUserFullName = $"{currentUser.FirstName} {currentUser.LastName}".Trim();
            }
            // If already Sold, preserve SoldAt/SoldByUser — only price/currency can be corrected
        }
        else if (product.State == ProductState.Sold)
        {
            // Transitioning away from Sold — clear all sale metadata
            product.SoldPrice = null;
            product.SoldCurrencyCode = DisplayCurrency.None;
            product.SoldAt = null;
            product.SoldByUserId = null;
            product.SoldByUserFullName = null;
        }

        product.State = request.State;
        product.IsPublic = request.IsPublic;
        product.Code = normalizedCode;
        product.CustomBarcode = normalizedBarcode;

        // ALWAYS process image updates to handle deletions (empty ImageOrder = delete all)
        var imageResult = await ProcessImageUpdatesAsync(product, request);
        if (imageResult.IsFailure)
        {
            return imageResult;
        }

        await context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return Result.Success();
    }

    private async Task<Result> ProcessImageUpdatesAsync(Product product, UpdateProductCommand request)
    {
        // CRITICAL: Process in correct order to prevent orphaned S3 files
        // 1. Delete old images first (validates we can proceed)
        // 2. Upload new images only if deletion succeeds
        // This ensures we never exceed max image limit on S3

        var deleteResult = await DeleteRemovedImages(product, request);
        if (deleteResult.IsFailure)
        {
            return deleteResult;
        }

        var newImageKeys = await UploadNewImagesAsync(product.Id, request.NewImages);
        if (newImageKeys.IsFailure)
        {
            return newImageKeys;
        }

        return await ApplyImageOrder(product, request, newImageKeys.Value);
    }

    private async Task<Result> DeleteRemovedImages(Product product, UpdateProductCommand request)
    {
        // No changes requested + not deleting all → skip
        if (!request.DeleteAllImages && (request.ImageOrder is null || request.ImageOrder.Count == 0))
            return Result.Success();

        var imagesToDelete = request.DeleteAllImages
            ? [.. product.Images]
            : GetImagesToDelete(product, request.ImageOrder!);

        if (imagesToDelete.Count == 0)
            return Result.Success();

        return await DeleteImagesFromS3AndDb(imagesToDelete);
    }

    private static List<ProductImage> GetImagesToDelete(Product product, IReadOnlyList<string> imageOrder)
    {
        var keepIds = imageOrder
            .Select(ImageOrderParser.Parse)
            .Where(r => r.IsSuccess && r.Value.IsExisting)
            .Select(r => r.Value.Id)
            .ToHashSet();

        return product.Images.Where(img => !keepIds.Contains(img.Id)).ToList();
    }

    private async Task<Result> DeleteImagesFromS3AndDb(List<ProductImage> images)
    {
        var imageKeys = images.Select(img => img.ImageKey).ToList();
        var result = await s3ImageService.DeleteProductImagesAsync(imageKeys);

        if (result.IsFailure)
            return Result.Failure(result.Error);

        if (result.Value.FailedKeys.Count > 0)
            return Result.Failure(
                ProductErrors.ImageDeletionPartialFailure(result.Value.FailedKeys.Count, imageKeys.Count)
            );

        context.ProductImages.RemoveRange(images);
        return Result.Success();
    }

    private async Task<Result<List<string>>> UploadNewImagesAsync(int productId, IReadOnlyList<IFormFile>? newImages)
    {
        if (newImages is null || newImages.Count == 0)
        {
            return Result.Success(new List<string>());
        }

        var uploadTasks = newImages.Select(async imageFile =>
        {
            await using var imageStream = imageFile.OpenReadStream();
            return await s3ImageService.UploadProductImageAsync(
                currentUser.TenantId!.Value,
                productId,
                imageStream,
                imageFile.FileName
            );
        });

        var results = await Task.WhenAll(uploadTasks);
        var failure = results.FirstOrDefault(r => r.IsFailure);

        return failure is not null
            ? Result.Failure<List<string>>(failure.Error)
            : Result.Success(results.Select(r => r.Value).ToList());
    }

    private async Task<int> NextSequenceAsync(int tenantId, int categoryId, CancellationToken ct)
    {
        var results = await context
            .Database.SqlQuery<int>(
                $"""
                MERGE ProductCodeCounters WITH (HOLDLOCK) AS t
                USING (VALUES ({tenantId}, {categoryId})) AS s (TenantId, CategoryId)
                ON t.TenantId = s.TenantId AND t.CategoryId = s.CategoryId
                WHEN MATCHED THEN UPDATE SET LastSequence = LastSequence + 1
                WHEN NOT MATCHED THEN INSERT (TenantId, CategoryId, LastSequence) VALUES ({tenantId}, {categoryId}, 1)
                OUTPUT INSERTED.LastSequence;
                """
            )
            .ToListAsync(ct);

        return results.Single();
    }

    private async Task<Result> ApplyImageOrder(Product product, UpdateProductCommand request, List<string> newImageKeys)
    {
        if (request.ImageOrder is null || request.ImageOrder.Count == 0 || request.DeleteAllImages)
            return Result.Success();

        var orderedItems = new List<(bool isExisting, int id, int order)>();

        for (var i = 0; i < request.ImageOrder.Count; i++)
        {
            var parseResult = ImageOrderParser.Parse(request.ImageOrder[i]);

            if (parseResult.IsFailure)
            {
                return Result.Failure(parseResult.Error);
            }

            var (isExisting, id) = parseResult.Value;

            if (isExisting)
            {
                if (product.Images.All(img => img.Id != id))
                {
                    return Result.Failure(ProductErrors.ImageNotFoundInRemaining(id));
                }
            }
            else // is new image
            {
                if (id < 0 || id >= newImageKeys.Count)
                {
                    return Result.Failure(ProductErrors.InvalidImageOrderFormat);
                }
            }

            orderedItems.Add((isExisting, id, i + 1));
        }

        // Apply display order to existing images and add new images
        foreach (var (isExisting, id, order) in orderedItems)
        {
            if (isExisting)
            {
                product.Images.First(img => img.Id == id).DisplayOrder = order;
            }
            else
            {
                context.ProductImages.Add(
                    new ProductImage
                    {
                        ProductId = product.Id,
                        ImageKey = newImageKeys[id],
                        DisplayOrder = order,
                        OriginalFileName = request.NewImages![id].FileName,
                    }
                );
            }
        }

        return Result.Success();
    }
}

internal static class ImageOrderFormat
{
    public const string ExistingPrefix = "existing:";
    public const string NewPrefix = "new:";
}

internal static class ImageOrderParser
{
    /// <summary>
    /// Parses an image order item into its type (existing/new) and ID.
    /// </summary>
    /// <returns>Result containing (IsExisting: bool, Id: int) tuple</returns>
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
