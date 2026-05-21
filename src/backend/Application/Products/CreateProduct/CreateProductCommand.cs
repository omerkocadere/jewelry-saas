using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Subscriptions;
using Microsoft.AspNetCore.Http;

namespace KuyumSmart.Application.Products.CreateProduct;

public sealed record CreateProductCommand : ICommand<int>, ITenantScoped, ICacheInvalidating
{
    /// <summary>
    /// Optional. If empty, a sequential code is auto-generated as {CategoryCode}-{sequence:D5}.
    /// </summary>
    public string? Code { get; init; }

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
    /// The user selects this explicitly; it is not automatically derived from the tenant's preferred currency.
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
    public ProductState State { get; init; } = ProductState.Draft;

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
    /// Images to upload. Array order determines DisplayOrder (first = main image with DisplayOrder 1).
    /// </summary>
    public IReadOnlyList<IFormFile>? Images { get; init; }

    IReadOnlyCollection<string> ICacheInvalidating.InvalidationTags => [CacheTags.TenantReport];
}

internal sealed partial class CreateProductCommandHandler(
    IApplicationDbContext context,
    ICurrentUser currentUser,
    IS3ImageService s3ImageService,
    IShortCodeService shortCodeService,
    ISubscriptionLimitService limitService,
    ILogger<CreateProductCommandHandler> logger
) : ICommandHandler<CreateProductCommand, int>
{
    public async Task<Result<int>> Handle(CreateProductCommand request, CancellationToken cancellationToken)
    {
        var limitCheck = await limitService.CanAddProductAsync(currentUser.TenantId!.Value);

        if (!limitCheck.IsAllowed)
        {
            return Result.Failure<int>(
                SubscriptionErrors.ProductLimitReached(limitCheck.CurrentCount, limitCheck.Limit ?? 0)
            );
        }

        var tenantId = currentUser.TenantId!.Value;

        string code;
        if (!string.IsNullOrWhiteSpace(request.Code))
        {
            code = request.Code.Trim();
            // WithDeleted() bypasses the soft-delete filter so that trashed products
            // also block re-use of their code (tenant filter still applies).
            if (await context.Products.WithDeleted().AnyAsync(p => p.Code == code, cancellationToken))
                return Result.Failure<int>(ProductErrors.CodeAlreadyExists(code));
        }
        else
        {
            var category = await context.Categories.FirstOrDefaultAsync(
                c => c.Id == request.CategoryId,
                cancellationToken
            );

            if (category is null)
                return Result.Failure<int>(ProductErrors.CategoryNotFound);

            // Loop until we land on a code that is not taken by any product (including
            // trashed / soft-deleted ones whose unique-index slot is still occupied).
            // In the normal case this executes exactly once; it only iterates when a
            // manually-entered code has already consumed a sequence number.
            do
            {
                var seq = await NextSequenceAsync(tenantId, request.CategoryId, cancellationToken);
                code = $"{category.Code}-{seq:D5}";
            } while (await context.Products.WithDeleted().AnyAsync(p => p.Code == code, cancellationToken));
        }

        // Validate CustomBarcode uniqueness within tenant (if provided)
        var normalizedBarcode = string.IsNullOrWhiteSpace(request.CustomBarcode) ? null : request.CustomBarcode.Trim();

        if (normalizedBarcode is not null)
        {
            var barcodeExists = await context.Products.AnyAsync(
                p => p.CustomBarcode == normalizedBarcode,
                cancellationToken
            );

            if (barcodeExists)
            {
                return Result.Failure<int>(ProductErrors.CustomBarcodeAlreadyExists(normalizedBarcode));
            }
        }

        // Verify store exists and belongs to current tenant
        var store = await context.Stores.FirstOrDefaultAsync(s => s.Id == request.StoreId, cancellationToken);

        if (store is null)
        {
            return Result.Failure<int>(ProductErrors.CreateStoreNotFound);
        }

        // Create product entity
        // Explicitly ignore Images property during mapping to prevent Mapster from trying to map IFormFile list to ProductImage list
        var product = request.Adapt<Product>();
        product.Code = code;
        product.CustomBarcode = normalizedBarcode;
        product.ProductName = string.IsNullOrWhiteSpace(request.ProductName) ? null : request.ProductName.Trim();
        product.Description = string.IsNullOrWhiteSpace(request.Description) ? null : request.Description.Trim();

        // Apply mode-specific field assignment — ensures opposing-mode fields are always null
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
            product.FixedCostInfo = null;
        }

        // Set sale metadata — always explicit to override any Mapster-mapped nulls
        if (request.State == ProductState.Sold)
        {
            product.SoldPrice = request.SoldPrice!.Value;
            product.SoldCurrencyCode = request.SoldCurrencyCode!.Value;
            product.SoldAt = DateTimeOffset.UtcNow;
            product.SoldByUserId = currentUser.UserId;
            product.SoldByUserFullName = $"{currentUser.FirstName} {currentUser.LastName}".Trim();
        }
        else
        {
            product.SoldPrice = null;
            product.SoldCurrencyCode = DisplayCurrency.None;
            product.SoldAt = null;
            product.SoldByUserId = null;
            product.SoldByUserFullName = null;
        }

        // TenantId is automatically set by TenantEntityInterceptor

        // Use transaction to ensure atomicity (Product + Images)
        using var transaction = await context.BeginTransactionAsync(cancellationToken);

        context.Products.Add(product);
        await context.SaveChangesAsync(cancellationToken);

        // Upload images to S3 if provided
        if (request.Images?.Count > 0)
        {
            var uploadTasks = request.Images.Select(
                async (imageFile, index) =>
                {
                    await using var imageStream = imageFile.OpenReadStream();
                    var uploadResult = await s3ImageService.UploadProductImageAsync(
                        currentUser.TenantId!.Value,
                        product.Id,
                        imageStream,
                        imageFile.FileName
                    );

                    return new { Result = uploadResult, Index = index };
                }
            );

            // Wait for all uploads to complete
            // results contains an array of objects { Result, Index } for each image
            var results = await Task.WhenAll(uploadTasks);

            // Check if ANY upload failed
            var failure = results.FirstOrDefault(r => r.Result.IsFailure);
            if (failure is not null)
            {
                // If any image fails, we must rollback the entire transaction (including the product creation)
                // Explicit rollback is not strictly required if we don't commit, but it's safer to be explicit.
                // However, since we are in a 'using' block, simply returning failure without committing
                // will cause the transaction to be disposed and rolled back automatically.

                // We return the error from the first failure found.
                return Result.Failure<int>(failure.Result.Error);
            }

            // Create ProductImage entities for successful uploads
            // DisplayOrder is based on array position: first image = DisplayOrder 1 (main image)
            var productImages = results
                .OrderBy(r => r.Index)
                .Select(r => new ProductImage
                {
                    ProductId = product.Id,
                    ImageKey = r.Result.Value,
                    DisplayOrder = r.Index + 1, // 1-based: first image (index 0) gets DisplayOrder 1
                    OriginalFileName = request.Images[r.Index].FileName, // Preserve user's uploaded filename
                });

            context.ProductImages.AddRange(productImages);
            await context.SaveChangesAsync(cancellationToken);
        }

        // Generate ShortCode using Sqids (TenantId + ProductId)
        // This must be done after product is saved to get the ID
        product.ShortCode = shortCodeService.Encode(currentUser.TenantId!.Value, product.Id);
        await context.SaveChangesAsync(cancellationToken);

        await transaction.CommitAsync(cancellationToken);

        var tenantTag = new KeyValuePair<string, object?>(KuyumSmartTelemetry.Tags.TenantId, tenantId);
        KuyumSmartTelemetry.Metrics.ProductsCreated.Add(1, tenantTag);
        LogProductCreated(LogCodes.ProductCreated, tenantId, product.Id, product.Code, request.Images?.Count ?? 0);

        return Result.Success(product.Id);
    }

    [LoggerMessage(
        Level = LogLevel.Information,
        Message = "Product created [{LogCode}] — TenantId: {TenantId}, ProductId: {ProductId}, Code: {Code}, Images: {ImageCount}",
        SkipEnabledCheck = true
    )]
    private partial void LogProductCreated(string logCode, int tenantId, int productId, string code, int imageCount);

    private async Task<int> NextSequenceAsync(int tenantId, int categoryId, CancellationToken ct)
    {
        // EF Core cannot compose over MERGE+OUTPUT (non-composable SQL).
        // ToListAsync executes the statement as-is; Single picks the one returned row.
        var results = await context
            .Database.SqlQuery<int>(
                $"""
                -- Atomically increment (or create) the counter for this tenant+category.
                -- HOLDLOCK upgrades to a serializable range lock so two concurrent calls
                -- cannot both see "not matched" and race to insert the first row.
                MERGE ProductCodeCounters WITH (HOLDLOCK) AS t

                -- The "new data" we want to upsert — EF passes these as safe parameters.
                USING (VALUES ({tenantId}, {categoryId})) AS s (TenantId, CategoryId)

                -- Match condition: find the counter row for this tenant+category pair.
                ON t.TenantId = s.TenantId AND t.CategoryId = s.CategoryId

                -- Row exists → just bump the sequence.
                WHEN MATCHED THEN UPDATE SET LastSequence = LastSequence + 1

                -- First product in this category for this tenant → create counter starting at 1.
                WHEN NOT MATCHED THEN INSERT (TenantId, CategoryId, LastSequence) VALUES ({tenantId}, {categoryId}, 1)

                -- Return the value that was actually written (post-increment).
                OUTPUT INSERTED.LastSequence;
                """
            )
            .ToListAsync(ct);

        return results.Single();
    }
}
