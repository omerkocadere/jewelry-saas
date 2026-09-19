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

    IReadOnlyCollection<string> ICacheInvalidating.InvalidationTags => [CacheTags.TenantReport, CacheTags.SalesReport];
}

internal sealed class UpdateProductCommandHandler(
    IApplicationDbContext context,
    ICurrentUser currentUser,
    IProductImageService ProductImageService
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

        // A piece that went out on a fiş comes back by cancelling that fiş, not by editing the card:
        // clearing the sale stamp here left the document completed and the piece on the shelf, so the
        // drawer went on holding money for stock the shop was free to sell again. Same question and
        // same wording as "Müsait Yap" — see ProductSaleLookup.
        //
        // Asked only when this save is the one that un-sells the piece, so an ordinary product edit
        // pays no query; and after the store check, so a stranger to the store is never told which
        // document holds it.
        if (
            UnsellsAPiece(product, request)
            && await context.CustodyRefusalAsync(request.Id, cancellationToken) is { } refusal
        )
        {
            return Result.Failure(refusal);
        }

        // The other half of the sale's seal: while the piece is sold, its register and its pricing mode
        // belong to the sale, because the sold side of every report reads the register live off the card
        // and the seal carries none of its own. See SoldPieceValuationLock.
        if (SoldPieceValuationLock.Refusal(product, request) is { } locked)
            return Result.Failure(locked);

        // ── 3. Resolve product code ────────────────────────────────────────────
        string normalizedCode;
        if (request.RegenerateCode)
        {
            // Auto-generate for the (possibly new) category, excluding self so a regeneration within the
            // same category works.
            var generated = await ProductHandlerHelpers.GenerateSequentialCodeAsync(
                context,
                tenantId,
                request.CategoryId,
                category.Code,
                excludeProductId: request.Id,
                cancellationToken
            );

            if (generated.IsFailure)
                return Result.Failure(generated.Error);

            normalizedCode = generated.Value;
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
        var normalizedBarcode = request.CustomBarcode.TrimToNull();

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
        product.ProductName = request.ProductName.TrimToNull();
        product.Description = request.Description.TrimToNull();
        product.State = request.State;
        product.IsPublic = request.IsPublic;
        product.Code = normalizedCode;
        product.CustomBarcode = normalizedBarcode;

        // ── 7. Image changes: keep the S3 side effects out of the DB write ──────
        // Determine which existing images are being removed (pure — uses the loaded product.Images).
        var imagesToDelete = GetImagesToDelete(product, request);

        // Upload any new images to S3 first (the upload is a non-idempotent side effect; it must run once,
        // outside the DB write that the execution strategy may auto-retry). No new images → empty key list.
        List<string> newImageKeys = [];
        if (request.NewImages?.Count > 0)
        {
            var uploadResult = await ProductHandlerHelpers.UploadImagesAsync(
                ProductImageService,
                currentUser.TenantId.Value,
                product.Id,
                request.NewImages,
                cancellationToken
            );
            if (uploadResult.IsFailure)
                return Result.Failure(uploadResult.Error);
            newImageKeys = uploadResult.Value;
        }

        // Stage DB changes: remove deleted rows (their S3 objects are deleted AFTER the commit, so we never
        // drop a file still referenced by a committed row), add new rows, apply the final DisplayOrder.
        if (imagesToDelete.Count > 0)
            context.ProductImages.RemoveRange(imagesToDelete);

        var orderResult = ApplyImageOrder(product, request, newImageKeys);
        if (orderResult.IsFailure)
        {
            // Invalid order after upload — delete the just-uploaded objects so they don't orphan.
            if (newImageKeys.Count > 0)
                await ProductImageService.DeleteProductImagesAsync(newImageKeys, cancellationToken);
            return orderResult;
        }

        // ── 8. Persist — a single SaveChanges. EF wraps it in an implicit transaction and the execution
        //       strategy auto-retries it, so no manual transaction is needed (and no change-tracker reset:
        //       a single-operation retry reuses the same staged changes correctly).
        try
        {
            await context.SaveChangesAsync(cancellationToken);
        }
        catch
        {
            // The DB write failed — delete the just-uploaded objects so they don't orphan, then surface it.
            if (newImageKeys.Count > 0)
                await ProductImageService.DeleteProductImagesAsync(newImageKeys, cancellationToken);
            throw;
        }

        // ── 9. Committed — now delete the removed images' S3 objects (delete-after-dereference). Best-effort:
        //       a delete failure only orphans S3 objects (cost only) and must not fail a saved update; such
        //       failures are surfaced via the StorageDeletionsFailed metric (emitted in ProductImageService).
        if (imagesToDelete.Count > 0)
            await ProductImageService.DeleteProductImagesAsync(
                [.. imagesToDelete.Select(img => img.ImageKey)],
                cancellationToken
            );

        return Result.Success();
    }

    /// <summary>
    /// Handles all three sale-state transitions:
    /// <list type="bullet">
    ///   <item>Not sold → Sold: stamps the whole sale, seal included.</item>
    ///   <item>Sold → Sold: corrects price/currency only; the rest of the stamp, and the has it sealed,
    ///   belong to a sale that has not changed.</item>
    ///   <item>Sold → Not sold: clears the stamp.</item>
    /// </list>
    /// For brand-new products (no prior state) see <c>CreateProductCommandHandler.ApplySaleMetadata</c>.
    /// </summary>
    /// <remarks>
    /// <b>Through the entity, not column by column.</b> This wrote the six <c>Sold*</c> columns by hand
    /// and so was a second copy of <see cref="Product.MarkSold"/> that the compiler had no way to keep
    /// in step — the edit form's state dropdown is a door a piece leaves the shelf by, and it would
    /// have been the one door that sealed no has. Runs after
    /// <c>ProductHandlerHelpers.ApplyPricingMode</c>, so the seal reads the card as it is being saved
    /// rather than as it arrived.
    /// </remarks>
    private void ApplySaleTransition(Product product, UpdateProductCommand request)
    {
        if (UnsellsAPiece(product, request))
        {
            // ClearSaleStamp rather than ReturnToStock: the form may be moving the piece to Draft or
            // Archived, and the handler assigns the requested state itself a few lines below.
            product.ClearSaleStamp();
            return;
        }

        // Not sold → not sold: nothing to stamp and nothing to clear.
        if (request.State != ProductState.Sold)
            return;

        if (product.State == ProductState.Sold)
        {
            product.CorrectSalePrice(request.SoldPrice!.Value, request.SoldCurrencyCode!.Value);
            return;
        }

        product.MarkSold(
            request.SoldPrice!.Value,
            request.SoldCurrencyCode!.Value,
            DateTimeOffset.UtcNow,
            currentUser.UserId,
            $"{currentUser.FirstName} {currentUser.LastName}".Trim()
        );
    }

    /// <summary>Whether this save is the one that takes a sold piece back off the books.</summary>
    /// <remarks>
    /// Named because two places read it and they must agree: the custody guard, which refuses when a
    /// completed fiş holds the piece, and <see cref="ApplySaleTransition"/>, which wipes the sale stamp.
    /// Spelled out at both, one of them would eventually be the transition the other did not think it
    /// was — and the guard reading it wider than the write is a query on every product edit, while
    /// reading it narrower is the hole this closed.
    /// </remarks>
    private static bool UnsellsAPiece(Product product, UpdateProductCommand request) =>
        product.State == ProductState.Sold && request.State != ProductState.Sold;

    // ── Image management ───────────────────────────────────────────────────────
    // S3 side effects are split from the DB transaction: new images upload BEFORE the transaction (via the
    // shared ProductHandlerHelpers.UploadImagesAsync), removed images' objects are deleted AFTER commit. The
    // handler orchestrates this; the helpers below are pure building blocks (resolve-to-delete, apply-order).

    /// <summary>
    /// Resolves which existing <see cref="ProductImage"/> rows the request removes: all of them when
    /// <see cref="UpdateProductCommand.DeleteAllImages"/> is set, otherwise those absent from the requested
    /// order. Pure — the S3 objects are deleted by the caller after the DB commit.
    /// </summary>
    private static List<ProductImage> GetImagesToDelete(Product product, UpdateProductCommand request)
    {
        if (request.DeleteAllImages)
            return [.. product.Images];

        if (request.ImageOrder is null || request.ImageOrder.Count == 0)
            return [];

        var keepIds = request
            .ImageOrder.Select(ImageOrderParser.Parse)
            .Where(r => r.IsSuccess && r.Value.IsExisting)
            .Select(r => r.Value.Id)
            .ToHashSet();

        return product.Images.Where(img => !keepIds.Contains(img.Id)).ToList();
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
                        OriginalFileName = Path.GetFileName(request.NewImages![id].FileName),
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
